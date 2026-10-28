using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Interactions from the rules summary (claude/rules.md in the project docs, rule ids in the names):
/// what Hearthstone does, checked on made-up cards (<see cref="RulesCards"/>).
///
/// Tests with a Skip describe rules the current engine doesn't follow yet; they are the target of
/// the engine refactor. Run them with <c>dotnet run --project tools/TestRunner/Engine -- Rules --skipped</c>
/// (or remove the Skip locally). When the engine starts passing one, remove its Skip.
/// </summary>
public class RulesTests
{
    private const string NotYet = "Rule not followed by the current engine yet: ";

    private static Game Start() => TestGame.Start(cards: RulesCards.Database);

    /// <summary>Sources of the triggers, deathrattles and Secrets that ran since the log had this many events.</summary>
    private static List<int> TriggeredSince(Game game, int logCount) =>
        game.Log.Skip(logCount).OfType<EffectTriggered>().Select(e => e.SourceId).ToList();

    private static Card PutSecret(Game game, Player player, Cards.CardDefinition secret)
    {
        game.PutSecret(player, secret);
        return player.Secrets.Last();
    }

    // ---------- R1: depth-first resolution ----------

    [Fact]
    public void R1_TriggersCausedByATrigger_ResolveBeforeTheNextQueuedTrigger()
    {
        var game = Start();
        var first = game.PutOnBoard(game.P2(), RulesCards.Echo);
        var second = game.PutOnBoard(game.P2(), RulesCards.Echo);
        var warden = game.PutOnBoard(game.P2(), RulesCards.Warden);
        var before = game.Log.Count;

        game.Play(RulesCards.Ripple).AssertOk();

        Assert.Equal(new[] { first.Id, warden.Id, second.Id, warden.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void R1_TriggersResolveBetweenTheStepsOfASpell()
    {
        // Blizzard on a Dragon Egg: the Whelp appears after the damage step and gets frozen too.
        var game = Start();
        game.PutOnBoard(game.P2(), RulesCards.Egg);

        game.Play(RulesCards.Frostfall).AssertOk();

        var whelp = Assert.Single(game.P2().Board, m => m.Definition == RulesCards.Whelp);
        Assert.True(whelp.IsFrozen);
    }

    [Fact]
    public void R1_EachMissileResolvesBeforeTheNextOne()
    {
        // Mad Bomber on a 1-health Dragon Egg: the Whelp appears after the first bomb, and the second
        // bomb can only hit the Whelp (the Egg is mortally wounded).
        var game = Start();
        game.PutOnBoard(game.P2(), RulesCards.Egg).Damage = 1;

        game.Play(RulesCards.Missiles).AssertOk();

        Assert.Empty(game.P2().Board);
    }

    // ---------- R2: order of play ----------

    [Fact]
    public void R2a_SecretPlayedEarlier_TriggersBeforeANewerMinion()
    {
        var game = Start();
        var secret = PutSecret(game, game.P2(), RulesCards.Watch);
        var spotter = game.PutOnBoard(game.P2(), RulesCards.Spotter);
        var before = game.Log.Count;

        game.Play(RulesCards.Footman).AssertOk();

        Assert.Equal(new[] { secret.Id, spotter.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void R2a_WeaponEquippedEarlier_TriggersBeforeANewerMinion()
    {
        var game = Start();
        var weapon = game.EquipWeapon(game.P1(), RulesCards.EotBlade);
        var imp = game.PutOnBoard(game.P1(), RulesCards.EotImp);
        var before = game.Log.Count;

        game.EndTurn().AssertOk();

        var ours = TriggeredSince(game, before).Where(id => id == weapon.Id || id == imp.Id).ToList();
        Assert.Equal(new[] { weapon.Id, imp.Id }, ours);
    }

    [Fact]
    public void R2d_DominantPlayer_IsPickedFromTheSeed_AndDoesNotChangeTheGamesRandomNumbers()
    {
        Game New(ulong seed, int? dominant = null) => new(new GameSetup
        {
            First = new PlayerSetup { Name = "A", Hero = TestCards.MageHero, Deck = TestGame.Motes(30).ToList() },
            Second = new PlayerSetup { Name = "B", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            Seed = seed,
            Cards = RulesCards.Database,
            CoinId = TestCards.CoinId,
            DominantPlayer = dominant,
        });

        var picked = Enumerable.Range(0, 20).Select(seed => New((ulong)seed).DominantPlayer.Index).ToList();
        Assert.Equal(picked, Enumerable.Range(0, 20).Select(seed => New((ulong)seed).DominantPlayer.Index).ToList());
        Assert.Contains(0, picked);
        Assert.Contains(1, picked);

        Assert.Equal(1, New(5, dominant: 1).DominantPlayer.Index);
        Assert.Equal(New(5, dominant: 0).Rng.NextULong(), New(5, dominant: 1).Rng.NextULong());
    }

    [Fact]
    public void R2a_DominantPlayersHero_IsOlderThanEverythingElse()
    {
        var game = TestGame.Start(cards: RulesCards.Database, dominantPlayer: 1);
        var minion = game.PutOnBoard(game.P1(), RulesCards.Footman);

        Assert.True(game.P2().Hero.Order < game.P1().Hero.Order);
        Assert.True(game.P1().Hero.Order < minion.Order);
    }

    [Fact]
    public void R2b_SimultaneousDamage_TriggersInOrderOfPlay_NotBoardOrder()
    {
        var game = Start();
        var older = game.PutOnBoard(game.P2(), RulesCards.Sufferer);
        var newer = game.Summon(game.P2(), RulesCards.Sufferer, position: 0)!; // newer, but on the left
        game.Settle();
        var before = game.Log.Count;

        game.Play(RulesCards.Ripple).AssertOk();

        Assert.Equal(new[] { older.Id, newer.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void DP1_DominantPlayersTriggers_ResolveFirst_RegardlessOfOrderOfPlay()
    {
        // Two Flesheating Ghouls: the dominant player's goes first even if it is newer.
        var game = TestGame.Start(cards: RulesCards.Database, dominantPlayer: 0);
        var theirs = game.PutOnBoard(game.P2(), RulesCards.Gravewatch);
        var ours = game.PutOnBoard(game.P1(), RulesCards.Gravewatch);
        var victim = game.PutOnBoard(game.P2(), RulesCards.Footman);
        var before = game.Log.Count;

        game.Play(RulesCards.Smite, victim).AssertOk();

        Assert.Equal(new[] { ours.Id, theirs.Id }, TriggeredSince(game, before));
    }

    // ---------- R4 / R5: mortally wounded characters ----------

    [Fact]
    public void R4_MortallyWoundedMinion_CanBeHealedBeforeTheDeathCheck()
    {
        // Baron Geddon and Healing Totem: the Totem drops to 0, heals itself and survives.
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Scorcher);
        var mender = game.PutOnBoard(game.P1(), RulesCards.Mender);

        game.EndTurn().AssertOk();

        Assert.Contains(mender, game.P1().Board);
        Assert.Equal(1, mender.Health);
    }

    [Fact]
    public void R5_SecretDoesNotFireOnAMortallyWoundedMinion()
    {
        // Explosive Runes, then Potion of Polymorph: the Potion stays.
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Runes);
        var potion = PutSecret(game, game.P2(), RulesCards.Potion);

        game.Play(RulesCards.Footman).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.Contains(potion, game.P2().Secrets);
        Assert.DoesNotContain(game.AllMinions, m => m.Definition == RulesCards.Sheep);
    }

    // ---------- R4 / Auras: when auras are updated ----------

    [Fact]
    public void R4a_AttackHealthAuraOfADeadMinion_StaysForTheDeathPhase()
    {
        // Stormwind Champion and Redemption: the aura is never found missing, so the damaged
        // 3/2 stays a 3/2 with 1 Health left.
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Revive);
        var champion = game.PutOnBoard(game.P2(), RulesCards.Champion);
        var footman = game.PutOnBoard(game.P2(), RulesCards.Footman);
        game.DealDamage(null, footman, 1);
        game.Settle();

        game.Play(RulesCards.Smite, champion).AssertOk();

        Assert.Contains(game.P2().Board, m => m.Definition == RulesCards.Champion);
        Assert.Equal(3, footman.Attack);
        Assert.Equal(1, footman.Health);
    }

    [Fact]
    public void R4a_Enrage_StartsAtTheAuraUpdate()
    {
        // The "whenever it's damaged" trigger resolves in the same phase, before the Enrage applies.
        var game = Start();
        var berserker = game.PutOnBoard(game.P2(), RulesCards.Berserk);

        game.Play(RulesCards.Ripple).AssertOk();

        Assert.Equal(2, game.P2().Hero.Armor);
        Assert.Equal(5, berserker.Attack);
    }

    [Fact]
    public void R4b_PlayedMinion_GivesItsAurasOnlyAfterTheOnPlayPhase()
    {
        // Auchenai Soulpriest isn't active yet when "whenever you play a card" heals.
        var game = Start();
        game.DealDamage(null, game.P1().Hero, 5);
        game.Settle();
        game.PutOnBoard(game.P1(), RulesCards.Medic);

        game.Play(RulesCards.Soulpriest).AssertOk();

        Assert.Equal(27, game.P1().Hero.Health);
    }

    [Fact]
    public void R4c_MortallyWoundedMinion_StillGivesItsAura()
    {
        // Auchenai Soulpriest is still in play until the Death Creation Step, so the heal after
        // the damage deals damage.
        var game = Start();
        var soulpriest = game.PutOnBoard(game.P1(), RulesCards.Soulpriest);
        game.DealDamage(null, game.P1().Hero, 5);
        game.Settle();

        game.Play(RulesCards.Drain, soulpriest).AssertOk();

        Assert.Equal(23, game.P1().Hero.Health);
        Assert.DoesNotContain(soulpriest, game.P1().Board);
    }

    // ---------- R6: a sequence stops when its subject is gone ----------

    [Fact]
    public void R6_PlayedMinionKilledByADeathrattleAfterItsBattlecry_DoesNotSetOffAfterSummonTriggers()
    {
        // Elven Archer onto Unstable Ghoul with Knife Juggler: the Archer dies before the Juggler's turn.
        var game = Start();
        var juggler = game.PutOnBoard(game.P1(), RulesCards.Juggler);
        var ghoul = game.PutOnBoard(game.P2(), RulesCards.Ghoul);

        game.Play(RulesCards.Archer, ghoul).AssertOk();

        Assert.Equal(30, game.P2().Hero.Health);
        Assert.Equal(new[] { juggler }, game.P1().Board);
        Assert.Equal(1, juggler.Health);
    }

    // ---------- R7: the Death phase ----------

    [Fact]
    public void R7_OlderDeathTrigger_ResolvesBeforeTheDeadMinionsDeathrattle()
    {
        var game = Start();
        var mourner = game.PutOnBoard(game.P1(), RulesCards.Mourner);
        var boomer = game.PutOnBoard(game.P1(), RulesCards.Boomer);
        var before = game.Log.Count;

        game.Play(RulesCards.Smite, boomer).AssertOk();

        Assert.Equal(new[] { mourner.Id, boomer.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void R7_OlderDeathrattle_ResolvesBeforeANewerDeathTrigger()
    {
        var game = Start();
        var boomer = game.PutOnBoard(game.P1(), RulesCards.Boomer);
        var mourner = game.PutOnBoard(game.P1(), RulesCards.Mourner);
        var before = game.Log.Count;

        game.Play(RulesCards.Smite, boomer).AssertOk();

        Assert.Equal(new[] { boomer.Id, mourner.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void R7_GivenDeathrattle_HasItsOwnPlaceInTheOrderOfPlay()
    {
        // Ancestral Spirit-like: a Deathrattle given after the Mourner arrived resolves after the
        // Mourner's trigger, while the minion's own Deathrattle resolves before it.
        var game = Start();
        var ghoul = game.PutOnBoard(game.P2(), RulesCards.Ghoul);
        var mourner = game.PutOnBoard(game.P2(), RulesCards.Mourner);
        game.GiveDeathrattle(ghoul, RulesCards.Seedling.Deathrattle);
        var before = game.Log.Count;

        game.Play(RulesCards.Smite, ghoul).AssertOk();

        Assert.Equal(new[] { ghoul.Id, mourner.Id, ghoul.Id }, TriggeredSince(game, before));
        var sprout = Assert.Single(game.P2().Board, m => m.Definition == RulesCards.Sprout);
        Assert.Equal(0, sprout.Damage); // summoned after the Ghoul's damage
    }

    [Fact]
    public void R7_MinionsDyingTogether_DoNotSeeEachOthersDeaths()
    {
        // Cult Master and a friendly minion killed by the same spell.
        var game = Start();
        game.PutOnBoard(game.P2(), RulesCards.Mourner).Damage = 2;
        game.PutOnBoard(game.P2(), RulesCards.Footman);

        game.Play(RulesCards.Ripple).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(0, game.P2().Hero.Armor);
    }

    [Fact]
    public void MPR1_TriggerOfAMinionBouncedByAnEarlierDeathrattle_DoesNotResolve()
    {
        // Anub'ar Ambusher then Cult Master: the Deathrattle returns the Cult Master before it can draw.
        var game = Start();
        game.PutOnBoard(game.P2(), RulesCards.Snatcher);
        game.PutOnBoard(game.P2(), RulesCards.Mourner);
        var snatcher = game.P2().Board[0];

        game.Play(RulesCards.Smite, snatcher).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Contains(game.P2().Hand, c => c.Definition == RulesCards.Mourner);
        Assert.Equal(0, game.P2().Hero.Armor);
    }

    // ---------- R9: the game ends when the sequence ends ----------

    [Fact]
    public void R9_BothHeroesDieInOneSequence_IsADraw()
    {
        var game = Start();
        game.P1().Hero.Damage = 29;
        game.P2().Hero.Damage = 25;
        game.PutOnBoard(game.P2(), RulesCards.Martyr);

        game.Play(RulesCards.Backfire).AssertOk();

        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Null(game.Winner);
    }

    [Fact]
    public void R9_HeroKilledByASecretBeforeCombat_LosesWithoutDealingDamage()
    {
        // The attack exception: the game is decided between the Preparation and Combat phases.
        var game = Start();
        game.P1().Hero.Damage = 28;
        game.EquipWeapon(game.P1(), RulesCards.Database.Get("T_DAGGER"));
        PutSecret(game, game.P2(), RulesCards.Trap);

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Same(game.P2(), game.Winner);
        Assert.Equal(30, game.P2().Hero.Health);
    }

    [Fact]
    public void R9_AttackerKillsItsOwnHeroInThePreparation_LosesBeforeCombat()
    {
        // Stormwind Knight into Explosive Trap at 2 Health each: the trap kills you, the game is
        // decided before combat, and you lose instead of a draw.
        var game = Start();
        game.P1().Hero.Damage = 28;
        game.P2().Hero.Damage = 28;
        var turtle = game.PutOnBoard(game.P1(), RulesCards.Turtle);
        PutSecret(game, game.P2(), RulesCards.Trap);

        game.Attack(turtle.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Same(game.P2(), game.Winner);
        Assert.Equal(2, game.P2().Hero.Health);
    }

    // ---------- R11: "after" triggers need to be there when the sequence starts ----------

    [Fact]
    public void R11_AfterSpellTrigger_SummonedByTheSpell_DoesNotReactToIt()
    {
        var game = Start();

        game.Play(RulesCards.CallPyro).AssertOk();

        var pyro = Assert.Single(game.P1().Board);
        Assert.Equal(0, pyro.Damage);
    }

    // ---------- S1: turns ----------

    [Fact]
    public void S1_StartOfTurnTriggers_ResolveBeforeTheDraw()
    {
        var game = Start();
        var dawn = game.PutOnBoard(game.P2(), RulesCards.Dawn);
        var before = game.Log.Count;

        game.EndTurn().AssertOk();

        var events = game.Log.Skip(before).ToList();
        var triggered = events.FindIndex(e => e is EffectTriggered t && t.SourceId == dawn.Id);
        var drawn = events.FindIndex(e => e is CardDrawn { PlayerIndex: 1 });
        Assert.True(triggered >= 0 && drawn > triggered, "start of turn triggers come before the draw");
    }

    // ---------- S2: playing a spell ----------

    [Fact]
    public void S2_DeathsFromOnPlayTriggers_AreProcessedBeforeTheSpellText()
    {
        // The Seedling dies to the Tutor's trigger, its Sprout appears and Ripple hits it.
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Teacher);
        game.PutOnBoard(game.P2(), RulesCards.Seedling);

        game.Play(RulesCards.Ripple).AssertOk();

        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void S2_AfterSpellTrigger_SeesMinionsSummonedByDeathrattlesOfTheSpell()
    {
        // Wild Pyromancer: it activates only after the spell's deaths and Deathrattles have resolved.
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Pyro);
        var seedling = game.PutOnBoard(game.P2(), RulesCards.Seedling);

        game.Play(RulesCards.Smite, seedling).AssertOk();

        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void S2_AfterSpellTrigger_OfAMinionKilledByTheSpell_DoesNotFire()
    {
        var game = Start();
        var pyro = game.PutOnBoard(game.P1(), RulesCards.Pyro);
        var turtle = game.PutOnBoard(game.P2(), RulesCards.Turtle);

        game.Play(RulesCards.Smite, pyro).AssertOk();

        Assert.Equal(0, turtle.Damage);
    }

    [Fact]
    public void SEC3_CounteredSpell_DoesNotOverload()
    {
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Counter);

        game.Play(RulesCards.Surge).AssertOk();

        Assert.Equal(30, game.P2().Hero.Health);
        Assert.Equal(0, game.P1().Overload);
    }

    [Fact]
    public void SEC3_CounteredSpell_StillSetsOffAfterSpellTriggers_In2017()
    {
        var game = Start();
        var pyro = game.PutOnBoard(game.P1(), RulesCards.Pyro);
        var turtle = game.PutOnBoard(game.P2(), RulesCards.Turtle);
        PutSecret(game, game.P2(), RulesCards.Counter);

        game.Play(RulesCards.Smite, turtle).AssertOk();

        Assert.Equal(1, turtle.Damage);
        Assert.Equal(1, pyro.Damage);
    }

    [Fact]
    public void SEC4_Counterspell_BeatsSpellbender_WhateverTheOrderTheyWerePlayed()
    {
        var game = Start();
        var turtle = game.PutOnBoard(game.P2(), RulesCards.Turtle);
        var bender = PutSecret(game, game.P2(), RulesCards.Bender);
        var counter = PutSecret(game, game.P2(), RulesCards.Counter);

        game.Play(RulesCards.Smite, turtle).AssertOk();

        Assert.Equal(0, turtle.Damage);
        Assert.Contains(bender, game.P2().Secrets);
        Assert.DoesNotContain(counter, game.P2().Secrets);
        Assert.DoesNotContain(game.P2().Board, m => m.Definition == RulesCards.BenderToken);
    }

    // ---------- S3: playing a minion ----------

    private static int IndexOf(Game game, int from, Func<GameEvent, bool> match) =>
        game.Log.Skip(from).Select((e, i) => (e, i)).First(x => match(x.e)).i;

    [Fact]
    public void S3_WheneverYouSummon_ResolvesBeforeTheBattlecry_AfterYouSummon_After()
    {
        // Starving Buzzard triggers in the Summon Resolution Step, before the Battlecry;
        // Knife Juggler in the After Summon phase, after it.
        var game = Start();
        var tide = game.PutOnBoard(game.P1(), RulesCards.Tide);
        var juggler = game.PutOnBoard(game.P1(), RulesCards.Juggler);
        var before = game.Log.Count;

        game.Play(RulesCards.Herald).AssertOk();

        var summonStep = IndexOf(game, before, e => e is EffectTriggered t && t.SourceId == tide.Id);
        var battlecry = IndexOf(game, before, e => e is DamageDealt { Amount: 2 });
        var afterSummon = IndexOf(game, before, e => e is EffectTriggered t && t.SourceId == juggler.Id);
        Assert.True(summonStep < battlecry && battlecry < afterSummon, $"{summonStep} < {battlecry} < {afterSummon}");
    }

    [Fact]
    public void S3_SummonsByASpell_AfterYouSummonEachTime_WheneverYouSummonAtTheEndOfThePhase()
    {
        var game = Start();
        var tide = game.PutOnBoard(game.P1(), RulesCards.Tide);
        var juggler = game.PutOnBoard(game.P1(), RulesCards.Juggler);
        var before = game.Log.Count;

        game.Play(RulesCards.TwoRecruits).AssertOk();

        Assert.Equal(new[] { juggler.Id, juggler.Id, tide.Id, tide.Id }, TriggeredSince(game, before));
    }

    [Fact]
    public void S3_AfterPlay_ResolvesBeforeAfterSummon_WhoeverIsDominant()
    {
        // Snipe-like (After Play) before Knife Juggler (After Summon), even though the Juggler's
        // owner is the dominant player.
        var game = Start();
        var spotter = game.PutOnBoard(game.P2(), RulesCards.Spotter);
        var juggler = game.PutOnBoard(game.P1(), RulesCards.Juggler);
        var before = game.Log.Count;

        game.Play(RulesCards.Footman).AssertOk();

        Assert.Equal(new[] { spotter.Id, juggler.Id }, TriggeredSince(game, before));
    }

    // ---------- S4, S5: playing a weapon, a Hero card ----------

    [Fact]
    public void S4_NewWeaponsBattlecry_ThenItsEquipped_ThenTheOldOneIsDestroyed()
    {
        var game = Start();
        game.EquipWeapon(game.P1(), RulesCards.OldAxe);
        var before = game.Log.Count;

        game.Play(RulesCards.NewAxe).AssertOk();

        var battlecry = IndexOf(game, before, e => e is DamageDealt { Amount: 1 });
        var equipped = IndexOf(game, before, e => e is WeaponEquipped);
        var destroyed = IndexOf(game, before, e => e is WeaponDestroyed);
        Assert.True(battlecry < equipped && equipped < destroyed, $"{battlecry} < {equipped} < {destroyed}");
        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Equal(RulesCards.NewAxe, game.P1().Weapon!.Definition);
    }

    [Fact]
    public void S5_HeroCard_ReplacesTheHero_ThenBattlecry_ThenTheHeroPower()
    {
        var game = Start();
        var before = game.Log.Count;

        game.Play(RulesCards.HeroCard).AssertOk();

        var hero = IndexOf(game, before, e => e is HeroReplaced);
        var battlecry = IndexOf(game, before, e => e is DamageDealt { Amount: 1 });
        var heroPower = IndexOf(game, before, e => e is HeroPowerReplaced);
        Assert.True(hero < battlecry && battlecry < heroPower, $"{hero} < {battlecry} < {heroPower}");
        Assert.Equal("T_HP_MEND", game.P1().HeroPower.Id);
        Assert.Equal(5, game.P1().Hero.Armor);
    }

    // ---------- S6: combat ----------

    [Fact]
    public void S6_ProposedAttackSecret_ResolvesBeforeAttackTriggers()
    {
        var game = Start();
        game.P1().Hero.Damage = 1;
        game.EquipWeapon(game.P1(), RulesCards.Blade);
        PutSecret(game, game.P2(), RulesCards.Trap);

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();

        // 29 - 2 (trap) + 2 (heal) = 29. Healing first would be capped at 30 and end at 28.
        Assert.Equal(29, game.P1().Hero.Health);
        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Fact]
    public void S6_CancelledCombat_DoesNotUseUpTheAttack()
    {
        // Truesilver into Novice Engineer with a Shadowboxer: no combat, and you can attack again.
        var game = Start();
        var striker = game.PutOnBoard(game.P1(), RulesCards.Striker);
        var footman = game.PutOnBoard(game.P2(), RulesCards.Footman);

        game.Attack(striker.Id, footman.Id).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(0, striker.Damage);
        Assert.True(striker.CanAttack, "the cancelled attack is not used up");
    }

    [Fact]
    public void S6_ChangedDefender_GetsANewProposedAttack_AttackEventOnlyForTheFinalOne()
    {
        // Noble Sacrifice turns an attack on the hero into an attack on its Defender: Secrets for
        // attacks on minions now trigger; the Attack event happens only for the Defender, so
        // "when your hero is attacked" there doesn't.
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Decoy);
        PutSecret(game, game.P2(), RulesCards.GuardTrap);
        game.PutOnBoard(game.P2(), RulesCards.Watchman);
        var turtle = game.PutOnBoard(game.P1(), RulesCards.Turtle);

        game.Attack(turtle.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(1, game.P2().Hero.Armor);
        Assert.Equal(30, game.P2().Hero.Health);
        Assert.DoesNotContain(game.P2().Board, m => m.Definition == RulesCards.Sprout);
    }

    // ---------- S8: drawing a card ----------

    [Fact]
    public void S8_DrawTriggers_ResolveBeforeACastsWhenDrawnCard()
    {
        // The opening hand and the first turn take 4 cards; the Tripwire is the 5th.
        var game = TestGame.Start(firstDeck: TestGame.Motes(4).Append(RulesCards.Tripwire).Concat(TestGame.Motes(25)), cards: RulesCards.Database);
        var scribe = game.PutOnBoard(game.P1(), RulesCards.Scribe);
        var before = game.Log.Count;

        game.DrawCard(game.P1());
        game.Settle();

        var events = game.Log.Skip(before).ToList();
        var triggered = events.FindIndex(e => e is EffectTriggered t && t.SourceId == scribe.Id);
        var cast = events.FindIndex(e => e is CardCastWhenDrawn);
        Assert.True(triggered >= 0 && cast > triggered, "the draw trigger comes before the card's effect");
        // Scribe for the Tripwire (1) + the Tripwire (2) + Scribe for the next card, drawn by the Tripwire (1).
        Assert.Equal(4, game.P1().Hero.Armor);
        Assert.Contains(game.P1().Hand, c => c.Definition == TestCards.Mote);
    }

    // ---------- R10b: trigger conditions and queuing conditions ----------

    [Fact]
    public void R10b_TriggerCondition_IsCheckedWhenTheTriggerResolves()
    {
        // The older minion's armor comes first, so "if you have 5 Armor" is true by the time the
        // newer one resolves, though it was false when both were queued.
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Armorer);
        game.PutOnBoard(game.P1(), RulesCards.Bulwark);

        game.EndTurn().AssertOk();

        Assert.Equal(6, game.P1().Hero.Armor);
    }

    [Fact]
    public void E13_QueuingCondition_FalseWhenQueued_TheTriggerDoesNotResolve()
    {
        // Nat Pagle and Alarm-o-Bot: the spell comes from the older minion, after the queue was made.
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Fisher);
        game.PutOnBoard(game.P1(), RulesCards.Hopeful);
        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Contains(game.P1().Hand, c => c.Definition == RulesCards.Smite);
        Assert.Equal(0, game.P1().Hero.Armor);
    }

    [Fact]
    public void E13_QueuingCondition_TrueWhenQueued_TheTriggerResolves()
    {
        var game = Start();
        game.Give(game.P1(), RulesCards.Smite);
        game.PutOnBoard(game.P1(), RulesCards.Fisher);
        game.PutOnBoard(game.P1(), RulesCards.Hopeful);
        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Equal(3, game.P1().Hero.Armor);
    }

    [Fact]
    public void E1_RedemptionLike_ResolvesAfterTheDeadMinionsDeathrattle()
    {
        // The Secret is older, but resolves last: the Ghoul's Deathrattle doesn't hit the returned Ghoul.
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Revive);
        var ghoul = game.PutOnBoard(game.P2(), RulesCards.Ghoul);
        var before = game.Log.Count;

        game.Play(RulesCards.Smite, ghoul).AssertOk();

        Assert.Empty(game.P2().Secrets);
        var returned = Assert.Single(game.P2().Board);
        Assert.Equal(RulesCards.Ghoul, returned.Definition);
        Assert.Equal(1, returned.Health);
        Assert.Equal(ghoul.Id, TriggeredSince(game, before).First());
    }

    [Fact]
    public void E13_RedemptionLike_BoardFilledBeforeItResolves_StaysHidden()
    {
        // Haunted Creeper and Redemption: there was room when the Secret queued, but the
        // Deathrattle's minion filled the board.
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Revive);
        var seedling = game.PutOnBoard(game.P2(), RulesCards.Seedling);
        for (var i = 0; i < 6; i++)
            game.PutOnBoard(game.P2(), RulesCards.Turtle);

        game.Play(RulesCards.Smite, seedling).AssertOk();

        Assert.Single(game.P2().Secrets);
        Assert.Equal(7, game.P2().Board.Count);
        Assert.Contains(game.P2().Board, m => m.Definition == RulesCards.Sprout);
        Assert.DoesNotContain(game.P2().Board, m => m.Definition == RulesCards.Seedling);
    }

    [Fact]
    public void E13_KodoLike_WithAFullHand_StaysHidden()
    {
        var game = Start();
        PutSecret(game, game.P2(), RulesCards.Kodo);
        while (!game.P2().IsHandFull)
            game.Give(game.P2(), TestCards.Mote);
        var turtle = game.PutOnBoard(game.P2(), RulesCards.Footman);

        game.Play(RulesCards.Smite, turtle).AssertOk();

        Assert.Single(game.P2().Secrets);
    }

    // ---------- V7: weapons are pending destroy ----------

    [Fact]
    public void V7_WeaponOnItsLastCharge_StillTriggersInThatPhase()
    {
        // Ice Breaker: the durability goes to 0 in combat, but the weapon breaks only in the
        // Death Creation Step, so its "damaged by this" trigger works.
        var game = Start();
        game.EquipWeapon(game.P1(), RulesCards.LastEdge);
        game.Settle();
        var turtle = game.PutOnBoard(game.P2(), RulesCards.Turtle);

        game.Attack(game.P1().Hero.Id, turtle.Id).AssertOk();

        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Null(game.P1().Weapon);
    }

    [Fact]
    public void V7_DestroyedWeapon_DiesInOrderOfPlayWithTheMinions()
    {
        // Blade Flurry with Death's Bite: the weapon is pending destroy; its Deathrattle comes in
        // the death phase, after the older minion's.
        var game = Start();
        var boomer = game.PutOnBoard(game.P1(), RulesCards.Boomer);
        var weapon = game.EquipWeapon(game.P1(), RulesCards.GrimBlade);
        game.Settle();
        var before = game.Log.Count;

        game.Play(RulesCards.Shatter).AssertOk();

        Assert.Equal(new[] { boomer.Id, weapon.Id }, TriggeredSince(game, before));
        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Null(game.P1().Weapon);
    }

    // ---------- E7: Forced Death Phase ----------

    [Fact]
    public void E7_BloodOfTheAncientOne_TheTwoDie_ThenTheAncientOneIsSummoned()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Mourner);
        game.PutOnBoard(game.P1(), RulesCards.Blood);
        game.PutOnBoard(game.P1(), RulesCards.Blood);

        game.EndTurn().AssertOk();

        Assert.Equal(2, game.P1().Hero.Armor); // Cult Master-like: both Bloods died
        Assert.Single(game.P1().Board, m => m.Definition == RulesCards.Ancient);
        Assert.DoesNotContain(game.P1().Board, m => m.Definition == RulesCards.Blood);
    }

    [Fact]
    public void E7_ForcedDeathPhase_TheDeathResolvesBeforeTheRestOfTheEffect()
    {
        // Ravenous Pterrordax: the destroyed minion's Deathrattle comes before the Adapt.
        var game = Start();
        var boomer = game.PutOnBoard(game.P1(), RulesCards.Boomer);
        var before = game.Log.Count;

        game.Play(RulesCards.Pterro, boomer).AssertOk();

        var armor = game.Log.Skip(before).OfType<ArmorGained>().Select(e => e.Amount).ToList();
        Assert.Equal(new[] { 2, 5 }, armor);
    }

    // ---------- Known bugs found while checking the rules ----------

    [Fact]
    public void B1_LifestealWithAuchenai_DamagesTheOwnHeroOnce()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), RulesCards.Soulpriest);
        var leech = game.PutOnBoard(game.P1(), RulesCards.Leech);

        game.Attack(leech.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
        Assert.Equal(28, game.P1().Hero.Health);
    }
}
