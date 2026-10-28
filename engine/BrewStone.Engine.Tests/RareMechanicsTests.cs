using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Quests, C'Thun, dormant minions, player-wide rules, attack conditions, event amounts,
/// weapon rules, extra turns and other rare mechanics, on made-up cards.
/// (The C'Thun card keeps its Hearthstone id because "wherever it is" effects look it up by id.)
/// </summary>
public class RareMechanicsTests
{
    private const string CardsJson = """
        { "id": "T_GIANT_QUEST", "name": "Giant Hunt", "type": "spell", "cost": 1, "quest": { "goal": 2, "reward": "T_TROPHY" },
          "triggers": [ { "on": "minionSummoned", "scope": "friendlyMinion", "where": { "minAttack": 3 }, "effects": [ { "do": "questProgress" } ] } ] },
        { "id": "T_TROPHY", "name": "Trophy", "type": "minion", "cost": 5, "attack": 8, "health": 8, "collectible": false },

        { "id": "OG_280", "name": "Old God", "type": "minion", "cost": 10, "attack": 6, "health": 6,
          "battlecry": [ { "do": "splitDamage", "amountFrom": "selfAttack", "among": "enemyCharacters" } ] },
        { "id": "T_CULTIST", "name": "Cultist", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "battlecry": [ { "do": "buffCthun", "attack": 2, "health": 2 } ] },
        { "id": "T_ZEALOT", "name": "Zealot", "type": "minion", "cost": 4, "attack": 3, "health": 3,
          "battlecry": [ { "do": "gainArmor", "amount": 10, "if": { "cthun": { "minAttack": 10 } } } ] },

        { "id": "T_SLEEPER", "name": "Sleeper", "type": "minion", "cost": 4, "attack": 20, "health": 20, "startsDormant": true },
        { "id": "T_ALARM", "name": "Alarm", "type": "spell", "cost": 0,
          "effects": [ { "do": "awaken", "card": "T_SLEEPER" } ] },
        { "id": "T_SEED", "name": "Seed", "type": "minion", "cost": 1, "attack": 0, "health": 1, "startsDormant": true,
          "triggers": [ { "on": "cardPlayed", "whileDormant": true, "if": { "playedThisTurn": { "min": 1 } },
                          "effects": [ { "do": "transform", "card": "T_BRAWLER", "to": "self" } ] } ] },

        { "id": "T_ILLUSIONIST", "name": "Illusionist", "type": "minion", "cost": 3, "attack": 3, "health": 4, "playerAuras": ["heroImmuneOnYourTurn"] },
        { "id": "T_DARK_PRIEST", "name": "Dark Priest", "type": "minion", "cost": 4, "attack": 3, "health": 5, "playerAuras": ["healingDamages"] },
        { "id": "T_PROPHET", "name": "Prophet", "type": "minion", "cost": 7, "attack": 7, "health": 7, "playerAuras": ["doubleSpellAndPower"] },
        { "id": "T_ARCHDRUID", "name": "Archdruid", "type": "minion", "cost": 4, "attack": 3, "health": 5, "playerAuras": ["chooseBoth"] },
        { "id": "T_SILENCER", "name": "Silencer", "type": "minion", "cost": 3, "attack": 3, "health": 5, "playerAuras": ["heroPowersDisabled"] },
        { "id": "T_TWIN_CASTER", "name": "Twin Caster", "type": "minion", "cost": 3, "attack": 1, "health": 5, "playerAuras": ["endOfTurnTwice"] },
        { "id": "T_TICKER", "name": "Ticker", "type": "minion", "cost": 2, "attack": 1, "health": 3,
          "triggers": [ { "on": "turnEnd", "effects": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] } ] },
        { "id": "T_TWO_WAYS", "name": "Two Ways", "type": "spell", "cost": 1, "chooseOne": ["T_WAY_DRAW", "T_WAY_ARMOR"] },
        { "id": "T_WAY_DRAW", "name": "Way of Books", "type": "spell", "cost": 1, "collectible": false, "effects": [ { "do": "draw" } ] },
        { "id": "T_WAY_ARMOR", "name": "Way of Bark", "type": "spell", "cost": 1, "collectible": false, "effects": [ { "do": "gainArmor", "amount": 3 } ] },
        { "id": "T_SHIFTER", "name": "Shapeshifter", "type": "minion", "cost": 5, "attack": 4, "health": 4,
          "chooseOne": ["T_CAT_FORM", "T_BEAR_FORM"], "chooseBoth": [ { "do": "transform", "card": "T_BEARCAT", "to": "self" } ] },
        { "id": "T_CAT_FORM", "name": "Cat Form", "type": "spell", "cost": 5, "collectible": false,
          "effects": [ { "do": "transform", "card": "T_CAT", "to": "self" } ] },
        { "id": "T_BEAR_FORM", "name": "Bear Form", "type": "spell", "cost": 5, "collectible": false,
          "effects": [ { "do": "transform", "card": "T_BEAR", "to": "self" } ] },
        { "id": "T_CAT", "name": "Cat", "type": "minion", "cost": 5, "attack": 4, "health": 4, "keywords": ["charge"], "collectible": false },
        { "id": "T_BEAR", "name": "Bear", "type": "minion", "cost": 5, "attack": 4, "health": 6, "keywords": ["taunt"], "collectible": false },
        { "id": "T_BEARCAT", "name": "Bearcat", "type": "minion", "cost": 5, "attack": 4, "health": 6, "keywords": ["charge", "taunt"], "collectible": false },

        { "id": "T_SANDWORM", "name": "Sandworm", "type": "minion", "cost": 8, "attack": 8, "health": 8,
          "triggers": [ { "on": "afterAttack", "scope": "self",
                          "effects": [ { "do": "extraAttack", "if": { "all": [ "attackedMinion", "defenderDied", "selfAlive" ] } } ] } ] },
        { "id": "T_RETRIBUTION", "name": "Retribution", "type": "spell", "cost": 1, "keywords": ["secret"],
          "triggers": [ { "on": "damageTaken", "scope": "friendlyHero", "effects": [ { "do": "damage", "amountFrom": "eventAmount", "to": "enemyHero" } ] } ] },
        { "id": "T_ARMORER", "name": "Armorer", "type": "minion", "cost": 5, "attack": 2, "health": 7,
          "triggers": [ { "on": "damageTaken", "scope": "any", "byThis": true, "effects": [ { "do": "gainArmor", "amountFrom": "eventAmount" } ] } ] },
        { "id": "T_MIRROR", "name": "Mirror", "type": "spell", "cost": 3, "keywords": ["secret"],
          "triggers": [ { "on": "spellText", "scope": "enemy", "if": { "castOn": { "type": "minion" } },
                          "effects": [ { "do": "summon", "card": "T_TURTLE" }, { "do": "redirectSpell" } ] } ] },

        { "id": "T_CLAWS", "name": "Claws", "type": "weapon", "cost": 1, "attack": 1, "durability": 3,
          "auras": [ { "attack": 2, "while": "hasSpellDamage" } ] },
        { "id": "T_GAUNTLET", "name": "Gauntlet", "type": "weapon", "cost": 2, "attack": 0, "durability": 2,
          "attackFromArmor": true, "cantAttackHeroes": true },
        { "id": "T_FLAIL", "name": "Flail", "type": "weapon", "cost": 5, "attack": 1, "durability": 3,
          "unlimitedAttacks": true, "cantAttackHeroes": true },
        { "id": "T_AXE_OF_AGES", "name": "Axe of Ages", "type": "weapon", "cost": 7, "attack": 7, "durability": 1, "loseAttackVsMinions": true },

        { "id": "T_TIME_SKIP", "name": "Time Skip", "type": "spell", "cost": 5, "effects": [ { "do": "extraTurn" } ] },
        { "id": "T_BLOOD_PRICE", "name": "Blood Price", "type": "spell", "cost": 1, "effects": [ { "do": "nextCostsHealth", "where": { "type": "spell" } } ] },
        { "id": "T_HERD", "name": "Herd", "type": "spell", "cost": 1,
          "effects": [ { "do": "thisTurn", "trigger": { "on": "minionPlayed", "scope": "friendlyMinion", "effects": [ { "do": "draw" } ] } } ] },
        { "id": "T_WISDOM_GIFT", "name": "Blessing", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "giveTrigger", "to": "target", "trigger": { "on": "attack", "scope": "self", "effects": [ { "do": "draw" } ] } } ] },
        { "id": "T_LAST_STAND", "name": "Last Stand", "type": "spell", "cost": 2, "effects": [ { "do": "thisTurnRule", "rule": "minionsSurvive" } ] },
        { "id": "T_BLOOD_QUEEN", "name": "Blood Queen", "type": "minion", "cost": 5, "attack": 1, "health": 6,
          "auras": [ { "to": "self", "attack": 1, "per": "discardedThisGame" } ] },
        { "id": "T_MORPHER", "name": "Morpher", "type": "minion", "cost": 1, "attack": 1, "health": 1, "shiftsInHand": { "type": "minion", "cost": 2 } },
        { "id": "T_MYSTERY", "name": "Mystery Box", "type": "spell", "cost": 1, "identifyInHand": ["T_BOX_ARMOR"],
          "effects": [ { "do": "draw" } ] },
        { "id": "T_BOX_ARMOR", "name": "Armored Box", "type": "spell", "cost": 1, "collectible": false,
          "effects": [ { "do": "draw" }, { "do": "gainArmor", "amount": 4 } ] },
        { "id": "T_SWAP_KING", "name": "Swap King", "type": "minion", "cost": 8, "attack": 5, "health": 5,
          "battlecry": [ { "do": "script", "name": "swapDecks" } ] },
        { "id": "T_LIGHTSPAWN", "name": "Lightborn", "type": "minion", "cost": 4, "attack": 0, "health": 5, "attackEqualsHealth": true },
        { "id": "T_SWARMER", "name": "Swarmer", "type": "minion", "cost": 3, "attack": 3, "health": 5, "attacksOnlyAfterHero": true },
        { "id": "T_SHIMMER", "name": "Shimmer", "type": "minion", "cost": 4, "attack": 4, "health": 4, "elusiveToEnemies": true },
        { "id": "T_FORGER", "name": "Smith", "type": "minion", "cost": 5, "attack": 4, "health": 6, "auras": [ { "weaponAttack": 2, "while": "damaged" } ] },
        { "id": "T_BIG_SPELL", "name": "Big Spell", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "buff", "attack": 2, "health": 2, "to": "target" } ] },
        { "id": "T_STONE_1", "name": "Small Stone", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 2, "to": "target" } ],
          "handTriggers": [ { "on": "armorGained", "effects": [ { "do": "transformInHand", "card": "T_STONE_2", "after": 3, "byAmount": true } ] } ] },
        { "id": "T_STONE_2", "name": "Stone", "type": "spell", "cost": 1, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 4, "to": "target" } ],
          "handTriggers": [ { "on": "armorGained", "effects": [ { "do": "transformInHand", "card": "T_STONE_3", "after": 3, "byAmount": true } ] } ] },
        { "id": "T_STONE_3", "name": "Big Stone", "type": "spell", "cost": 1, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 6, "to": "target" } ] },
        { "id": "T_DOUBLE_ARMOR", "name": "Double Armor", "type": "spell", "cost": 1,
          "effects": [ { "do": "gainArmor", "amount": 2 }, { "do": "gainArmor", "amount": 2 } ] },
        { "id": "T_FORK", "name": "Fork", "type": "spell", "cost": 1, "requires": { "enemyMinions": 2 },
          "effects": [ { "do": "damage", "amount": 2, "to": { "from": "enemyMinions", "random": 2 } } ] },
        { "id": "T_OIL", "name": "Oil", "type": "spell", "cost": 1, "requires": { "weapon": true },
          "effects": [ { "do": "buffWeapon", "attack": 2 } ] },
        { "id": "T_FLAME", "name": "Flame", "type": "spell", "cost": 4, "target": "anyCharacter",
          "effects": [ { "do": "damage", "amount": 6, "to": "target" } ] },
        { "id": "T_BANE", "name": "Bane", "type": "weapon", "cost": 1, "attack": 1, "durability": 3, "keepsEnchantments": true,
          "deathrattle": [ { "do": "script", "name": "kingsbane" } ] },
        { "id": "T_RANG", "name": "Rang", "type": "spell", "cost": 1, "requires": { "weapon": true }, "target": "anyMinion",
          "effects": [ { "do": "script", "name": "doomerang", "to": "target" } ] },
        { "id": "T_TWIN_SOUL", "name": "Twin Soul", "type": "minion", "cost": 7, "attack": 1, "health": 1,
          "battlecry": [ { "do": "script", "name": "lynessa" } ] }
        """;

    private static readonly CardDatabase Cards = TestCards.With(CardsJson);

    private static CardDefinition Card(string id) => Cards.Get(id);

    private static CardDefinition Flame => Card("T_FLAME");

    private static Game Start(IPlayerChoices? choices = null, IEnumerable<CardDefinition>? firstDeck = null,
        IEnumerable<CardDefinition>? secondDeck = null)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = TestCards.MageHero, Deck = (firstDeck ?? TestGame.Motes(30)).ToList() },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.WarlockHero, Deck = (secondDeck ?? TestGame.Motes(30)).ToList() },
            Seed = 7,
            ShuffleDecks = false,
            Cards = Cards,
            CoinId = TestCards.CoinId,
            Choices = choices ?? RandomChoices.Instance,
        });
        game.Start();
        game.P1().Hand.Clear();
        game.P2().Hand.Clear();
        return game;
    }

    private static void PassTurns(Game game, int count)
    {
        for (var i = 0; i < count; i++)
            game.EndTurn().AssertOk();
    }

    #region Quests and C'Thun

    [Fact]
    public void Quest_CountsProgress_AndGivesTheRewardAtTheGoal()
    {
        var game = Start();
        game.Play(Card("T_GIANT_QUEST")).AssertOk();
        Assert.NotNull(game.P1().Quest);

        game.PutOnBoard(game.P1(), TestCards.Brawler);   // 3 attack: counts
        game.PutOnBoard(game.P1(), TestCards.Footman);   // 2 attack: doesn't
        Assert.Equal(1, game.P1().Quest!.Progress);

        game.PutOnBoard(game.P1(), TestCards.Brawler);
        Assert.Null(game.P1().Quest);
        Assert.Equal("T_TROPHY", Assert.Single(game.P1().Hand).Definition.Id);
        Assert.Contains(game.Log, e => e is QuestCompleted { RewardId: "T_TROPHY" });
    }

    [Fact]
    public void Quest_StartsInTheOpeningHand()
    {
        var deck = TestGame.Motes(29).Append(Card("T_GIANT_QUEST"));
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = TestCards.MageHero, Deck = deck.ToList() },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            Seed = 3,
            Cards = Cards,
            CoinId = TestCards.CoinId,
        });
        game.Start();

        Assert.Contains(game.P1().Hand, c => c.Definition.Id == "T_GIANT_QUEST");
    }

    [Fact]
    public void Quest_OnlyOneAtATime()
    {
        var game = Start();
        game.Play(Card("T_GIANT_QUEST")).AssertOk();
        game.Play(Card("T_GIANT_QUEST")).AssertFails("Quest");
    }

    [Fact]
    public void Cthun_IsBuffedWherever_AndItsBattlecryUsesItsAttack()
    {
        var game = Start();
        var cthun = game.Give(game.P1(), Card("OG_280"));
        game.Play(Card("T_CULTIST")).AssertOk();
        game.Play(Card("T_CULTIST")).AssertOk();
        Assert.Equal(4, cthun.BuffAttack);
        Assert.Equal(10, game.CthunAttack(game.P1()));

        // A C'Thun that wasn't there yet gets the bonuses too.
        game.P1().Hand.Remove(cthun);
        var fresh = game.Give(game.P1(), Card("OG_280"));
        Assert.Equal(4, fresh.BuffAttack);

        game.P1().SetMana(10);
        var before = game.P2().Hero.Health;
        game.PlayCard(fresh.Id).AssertOk();
        Assert.Equal(before - 10, game.P2().Hero.Health); // no enemy minions: all 10 hit the hero
    }

    [Fact]
    public void CthunCondition_ChecksItsAttack()
    {
        var game = Start();
        game.Play(Card("T_ZEALOT")).AssertOk();
        Assert.Equal(0, game.P1().Hero.Armor);

        game.Play(Card("T_CULTIST")).AssertOk();
        game.Play(Card("T_CULTIST")).AssertOk();
        game.Play(Card("T_ZEALOT")).AssertOk();
        Assert.Equal(10, game.P1().Hero.Armor);
    }

    #endregion

    #region Dormant

    [Fact]
    public void DormantMinions_CantBeAttackedTargetedOrDamaged_UntilTheyAwaken()
    {
        var game = Start();
        game.Play(Card("T_SLEEPER")).AssertOk();
        var sleeper = game.P1().Board.Single();
        Assert.True(sleeper.IsDormant);
        Assert.False(sleeper.CanAttack);

        game.EndTurn().AssertOk();
        var archer = game.Give(game.P2(), TestCards.Archer);
        game.P2().SetMana(10);
        Assert.DoesNotContain(sleeper, game.GetValidTargets(archer.Definition, game.P2()));
        var footman = game.PutOnBoard(game.P2(), TestCards.Footman);
        Assert.DoesNotContain(sleeper, game.GetValidAttackTargets(footman));
        game.DealDamage(null, sleeper, 5);
        Assert.Equal(20, sleeper.Health);

        game.EndTurn().AssertOk();
        game.Play(Card("T_ALARM")).AssertOk();
        Assert.False(sleeper.IsDormant);
        Assert.Contains(game.Log, e => e is DormancyChanged { Dormant: false });
    }

    [Fact]
    public void DormantTriggers_WorkOnlyWhileDormant()
    {
        var game = Start();
        game.Play(Card("T_SEED")).AssertOk();
        Assert.True(game.P1().Board.Single().IsDormant);

        game.Play(TestCards.Mote).AssertOk();
        game.Play(TestCards.Mote).AssertOk();

        Assert.Contains(game.P1().Board, m => m.Definition == TestCards.Brawler);
        Assert.DoesNotContain(game.P1().Board, m => m.Definition.Id == "T_SEED");
    }

    #endregion

    #region Player auras

    [Fact]
    public void HeroImmuneOnYourTurn_OnlyDuringYourTurn()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_ILLUSIONIST"));
        game.DealDamage(null, game.P1().Hero, 5);
        Assert.Equal(30, game.P1().Hero.Health);

        game.EndTurn().AssertOk();
        game.DealDamage(null, game.P1().Hero, 5);
        Assert.Equal(25, game.P1().Hero.Health);
    }

    [Fact]
    public void HealingDamages_TurnsHealsIntoDamage()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_DARK_PRIEST"));
        var turtle = game.PutOnBoard(game.P2(), TestCards.Turtle);
        game.Play(TestCards.Medic, turtle).AssertOk();
        Assert.Equal(1, turtle.Health);
    }

    [Fact]
    public void DoubleSpellAndPower_DoublesSpellsAndHeroPower_AndStacks()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_PROPHET"));
        game.P1().SetMana(10);
        game.UseHeroPower(game.P2().Hero.Id).AssertOk();      // Ping: 1 → 2
        Assert.Equal(28, game.P2().Hero.Health);

        game.PutOnBoard(game.P1(), Card("T_PROPHET"));
        game.Play(Flame, game.P2().Hero).AssertOk();     // 6 x 4
        Assert.Equal(28 - 24, game.P2().Hero.Health);
    }

    [Fact]
    public void ChooseBoth_PlaysEveryOption()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_ARCHDRUID"));
        game.Play(Card("T_TWO_WAYS")).AssertOk();
        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Single(game.P1().Hand);
    }

    [Fact]
    public void ChooseBoth_SelfTransformingMinion_BecomesItsCombinedForm()
    {
        // Fandral Staghelm + Druid of the Claw: one 4/6 with Charge and Taunt, not a crash trying
        // to transform the minion a second time.
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_ARCHDRUID"));

        game.Play(Card("T_SHIFTER")).AssertOk();

        var shifted = game.P1().Board.Last();
        Assert.Equal("T_BEARCAT", shifted.Definition.Id);
        Assert.Equal(2, game.P1().Board.Count);
    }

    [Fact]
    public void ChooseOne_SelfTransformingMinion_WithoutChooseBoth_UsesTheChosenForm()
    {
        var game = Start();
        var card = game.Give(game.P1(), Card("T_SHIFTER"));
        game.P1().SetMana(10);

        game.PlayCard(card.Id, option: 1).AssertOk();

        Assert.Equal("T_BEAR", game.P1().Board.Last().Definition.Id);
    }

    [Fact]
    public void HeroPowersDisabled_ForBothPlayers()
    {
        var game = Start();
        game.PutOnBoard(game.P2(), Card("T_SILENCER"));
        game.P1().SetMana(10);
        game.UseHeroPower(game.P2().Hero.Id).AssertFails("disabled");
    }

    [Fact]
    public void EndOfTurnTwice_RunsEndOfTurnTriggersTwice()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_TICKER"));
        game.PutOnBoard(game.P1(), Card("T_TWIN_CASTER"));
        game.EndTurn().AssertOk();
        Assert.Equal(28, game.P2().Hero.Health);
    }

    #endregion

    #region Attacks and amounts

    [Fact]
    public void ExtraAttack_AfterKillingAMinion()
    {
        var game = Start();
        var worm = game.PutOnBoard(game.P1(), Card("T_SANDWORM"));
        var first = game.PutOnBoard(game.P2(), TestCards.Footman);
        var second = game.PutOnBoard(game.P2(), TestCards.Footman);

        game.Attack(worm.Id, first.Id).AssertOk();
        game.Attack(worm.Id, second.Id).AssertOk();
        game.Attack(worm.Id, game.P2().Hero.Id).AssertOk();     // killed again: one more
        game.Attack(worm.Id, game.P2().Hero.Id).AssertFails();  // the hero didn't die
    }

    [Fact]
    public void EventAmount_DealsThatMuchDamage()
    {
        var game = Start();
        game.Play(Card("T_RETRIBUTION")).AssertOk();
        game.EndTurn().AssertOk();

        game.DealDamage(game.P2().Hero, game.P1().Hero, 4);
        game.Settle();
        Assert.Equal(26, game.P2().Hero.Health);
    }

    [Fact]
    public void ByThis_GainsArmorForDamageItDeals()
    {
        var game = Start();
        var armorer = game.PutOnBoard(game.P1(), Card("T_ARMORER"));
        var turtle = game.PutOnBoard(game.P2(), TestCards.Turtle);
        game.Attack(armorer.Id, turtle.Id).AssertOk();
        Assert.Equal(2, game.P1().Hero.Armor);

        game.DealDamage(null, turtle, 1); // not by the Armorer
        Assert.Equal(2, game.P1().Hero.Armor);
    }

    [Fact]
    public void RedirectSpell_SecretSummonsTheNewTarget()
    {
        var game = Start();
        game.Play(Card("T_MIRROR")).AssertOk();
        var footman = game.PutOnBoard(game.P1(), TestCards.Footman);
        game.EndTurn().AssertOk();

        // Cast on the hero: the secret stays.
        game.Play(Flame, game.P1().Hero).AssertOk();
        Assert.Single(game.P1().Secrets);

        game.Play(Flame, footman).AssertOk();
        Assert.Empty(game.P1().Secrets);
        Assert.Contains(footman, game.P1().Board);
        Assert.DoesNotContain(game.P1().Board, m => m.Definition == TestCards.Turtle); // the turtle took the Fireball
    }

    #endregion

    #region Weapons

    [Fact]
    public void WeaponAura_WhileYouHaveSpellDamage()
    {
        var game = Start();
        game.Play(Card("T_CLAWS")).AssertOk();
        Assert.Equal(1, game.P1().Weapon!.Attack);

        game.PutOnBoard(game.P1(), TestCards.Apprentice);
        Assert.Equal(3, game.P1().Weapon!.Attack);
    }

    [Fact]
    public void AttackFromArmor_AndCantAttackHeroes()
    {
        var game = Start();
        game.Play(Card("T_GAUNTLET")).AssertOk();
        game.GainArmor(game.P1(), 4);
        game.Settle();
        Assert.Equal(4, game.P1().Weapon!.Attack);

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertFails();
        var turtle = game.PutOnBoard(game.P2(), TestCards.Turtle);
        game.Attack(game.P1().Hero.Id, turtle.Id).AssertOk();
    }

    [Fact]
    public void UnlimitedAttacks_AgainstMinions()
    {
        var game = Start();
        game.Play(Card("T_FLAIL")).AssertOk();
        game.GainArmor(game.P1(), 20);
        for (var i = 0; i < 3; i++)
            game.Attack(game.P1().Hero.Id, game.PutOnBoard(game.P2(), TestCards.Turtle).Id).AssertOk();
    }

    [Fact]
    public void LoseAttackVsMinions_KeepsDurability()
    {
        var game = Start();
        game.Play(Card("T_AXE_OF_AGES")).AssertOk();
        game.GainArmor(game.P1(), 20);
        game.Attack(game.P1().Hero.Id, game.PutOnBoard(game.P2(), TestCards.Turtle).Id).AssertOk();
        Assert.Equal(6, game.P1().Weapon!.Attack);
        Assert.Equal(1, game.P1().Weapon!.Durability);
    }

    [Fact]
    public void WeaponAttackAura_FromAMinion()
    {
        var game = Start();
        game.Play(Card("T_CLAWS")).AssertOk();
        var smith = game.PutOnBoard(game.P1(), Card("T_FORGER"));
        Assert.Equal(1, game.P1().Weapon!.Attack);
        game.DealDamage(null, smith, 1);
        game.Settle();
        Assert.Equal(3, game.P1().Weapon!.Attack);
    }

    #endregion

    #region Turns, costs, hands

    [Fact]
    public void ExtraTurn_TheSamePlayerGoesAgain()
    {
        var game = Start();
        game.Play(Card("T_TIME_SKIP")).AssertOk();
        game.EndTurn().AssertOk();
        Assert.Equal(game.P1(), game.CurrentPlayer);
        game.EndTurn().AssertOk();
        Assert.Equal(game.P2(), game.CurrentPlayer);
    }

    [Fact]
    public void NextCostsHealth_PaysWithHealth()
    {
        var game = Start();
        game.Play(Card("T_BLOOD_PRICE")).AssertOk();
        var fireball = game.Give(game.P1(), Flame);
        game.P1().SetMana(0);
        game.PlayCard(fireball.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(30 - Flame.Cost, game.P1().Hero.Health);

        var second = game.Give(game.P1(), Flame);
        game.PlayCard(second.Id, game.P2().Hero.Id).AssertFails();
    }

    [Fact]
    public void ThisTurnTrigger_EndsWithTheTurn()
    {
        var game = Start();
        game.Play(Card("T_HERD")).AssertOk();
        game.Play(TestCards.Mote).AssertOk();
        Assert.Single(game.P1().Hand);

        PassTurns(game, 2);
        var handBefore = game.P1().Hand.Count;
        game.Play(TestCards.Mote).AssertOk();
        Assert.Equal(handBefore, game.P1().Hand.Count);
    }

    [Fact]
    public void GiveTrigger_WorksForTheCaster()
    {
        var game = Start();
        var footman = game.PutOnBoard(game.P1(), TestCards.Footman);
        game.Play(Card("T_WISDOM_GIFT"), footman).AssertOk();
        game.Attack(footman.Id, game.P2().Hero.Id).AssertOk();
        Assert.Single(game.P1().Hand);
    }

    [Fact]
    public void MinionsSurvive_ThisTurnOnly()
    {
        var game = Start();
        var footman = game.PutOnBoard(game.P1(), TestCards.Footman);
        game.Play(Card("T_LAST_STAND")).AssertOk();
        game.DealDamage(null, footman, 10);
        game.Settle();
        Assert.Equal(1, footman.Health);
        Assert.Contains(footman, game.P1().Board);

        game.EndTurn().AssertOk();
        game.DealDamage(null, footman, 10);
        game.Settle();
        Assert.DoesNotContain(footman, game.P1().Board);
    }

    [Fact]
    public void AuraPer_CountsDiscards()
    {
        var game = Start();
        var queen = game.PutOnBoard(game.P1(), Card("T_BLOOD_QUEEN"));
        game.Give(game.P1(), TestCards.Mote);
        game.Give(game.P1(), TestCards.Mote);
        game.DiscardRandomCard(game.P1());
        game.DiscardRandomCard(game.P1());
        game.Settle();
        Assert.Equal(3, queen.Attack);
    }

    [Fact]
    public void ShiftsInHand_EveryTurn()
    {
        var game = Start();
        game.Give(game.P1(), Card("T_MORPHER"));
        PassTurns(game, 2);
        var shifted = game.P1().Hand.First(c => c.Definition.Id != "T_MOTE");
        Assert.Equal(2, shifted.Definition.Cost);
        Assert.Equal(CardType.Minion, shifted.Definition.Type);
        Assert.NotNull(shifted.ShiftsInto);
    }

    [Fact]
    public void IdentifyInHand_BecomesAVariant()
    {
        var game = Start();
        game.Give(game.P1(), Card("T_MYSTERY"));
        Assert.Equal("T_BOX_ARMOR", Assert.Single(game.P1().Hand).Definition.Id);
    }

    [Fact]
    public void SwapDecks_CardsChangeOwner()
    {
        var game = Start(secondDeck: Enumerable.Repeat(TestCards.Footman, 30));
        game.Play(Card("T_SWAP_KING")).AssertOk();
        Assert.All(game.P1().Deck, c => Assert.Equal(TestCards.Footman, c.Definition));
        Assert.All(game.P1().Deck, c => Assert.Equal(game.P1(), c.Owner));
        Assert.All(game.P2().Deck, c => Assert.Equal(TestCards.Mote, c.Definition));
    }

    #endregion

    #region Minion rules

    [Fact]
    public void AttackEqualsHealth()
    {
        var game = Start();
        var light = game.PutOnBoard(game.P1(), Card("T_LIGHTSPAWN"));
        Assert.Equal(5, light.Attack);
        game.DealDamage(null, light, 2);
        Assert.Equal(3, light.Attack);
    }

    [Fact]
    public void AttacksOnlyAfterHero()
    {
        var game = Start();
        var swarmer = game.PutOnBoard(game.P1(), Card("T_SWARMER"));
        game.Attack(swarmer.Id, game.P2().Hero.Id).AssertFails();

        game.Play(TestCards.Dagger).AssertOk();
        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();
        game.Attack(swarmer.Id, game.P2().Hero.Id).AssertOk();
    }

    [Fact]
    public void ElusiveToEnemies_OnlyItsOwnerCanTargetIt()
    {
        var game = Start();
        var shimmer = game.PutOnBoard(game.P1(), Card("T_SHIMMER"));
        Assert.Contains(shimmer, game.GetValidTargets(Flame, game.P1()));
        Assert.DoesNotContain(shimmer, game.GetValidTargets(Flame, game.P2()));
    }

    [Fact]
    public void SpellsCastOnYourMinions_CanBeCastAgain()
    {
        var game = Start();
        var footman = game.PutOnBoard(game.P1(), TestCards.Footman);
        game.Play(Card("T_BIG_SPELL"), footman).AssertOk();
        game.Play(Card("T_BIG_SPELL"), footman).AssertOk();
        game.Play(Card("T_TWIN_SOUL")).AssertOk();

        var twin = game.P1().Board.Single(m => m.Definition.Id == "T_TWIN_SOUL");
        Assert.Equal(5, twin.Attack);
        Assert.Equal(5, twin.Health);
    }

    #endregion

    #region Fixes found in play

    [Fact]
    public void PlayRequirements_MakeTheCardUnplayable()
    {
        var game = Start();
        game.Play(Card("T_FORK")).AssertFails("enemy minions");
        game.PutOnBoard(game.P2(), TestCards.Turtle);
        game.Play(Card("T_FORK")).AssertFails("enemy minions");
        game.PutOnBoard(game.P2(), TestCards.Turtle);
        game.Play(Card("T_FORK")).AssertOk();

        game.Play(Card("T_OIL")).AssertFails("weapon");
        game.Play(TestCards.Dagger).AssertOk();
        game.Play(Card("T_OIL")).AssertOk();
    }

    [Fact]
    public void Quests_AreNeverInRandomPools()
    {
        var game = Start();
        Assert.DoesNotContain(game.RandomCardPool(new Cards.Effects.Filter { Type = CardType.Spell }), c => c.Quest is not null);
    }

    [Fact]
    public void Spellstone_UpgradesThroughEveryStage()
    {
        var game = Start();
        var stone = game.Give(game.P1(), Card("T_STONE_1"));
        game.GainArmor(game.P1(), 2);
        game.Settle();
        Assert.Equal("T_STONE_1", Assert.Single(game.P1().Hand).Definition.Id);

        game.GainArmor(game.P1(), 1);
        game.Settle();
        Assert.Equal("T_STONE_2", Assert.Single(game.P1().Hand).Definition.Id);

        game.GainArmor(game.P1(), 3);
        game.Settle();
        Assert.Equal("T_STONE_3", Assert.Single(game.P1().Hand).Definition.Id);
    }

    [Fact]
    public void Spellstone_BigGainSkipsAStage_AndQueuedGainsAllCount()
    {
        var game = Start();
        game.Give(game.P1(), Card("T_STONE_1"));
        game.GainArmor(game.P1(), 6);
        game.Settle();
        Assert.Equal("T_STONE_3", Assert.Single(game.P1().Hand).Definition.Id);

        game.P1().Hand.Clear();
        game.Give(game.P1(), Card("T_STONE_1"));
        game.Play(Card("T_DOUBLE_ARMOR")).AssertOk();  // two gains of 2 before the triggers resolve
        Assert.Equal("T_STONE_2", Assert.Single(game.P1().Hand).Definition.Id);
        Assert.Equal(1, game.P1().Hand[0].Progress);
    }

    [Fact]
    public void SummoningHeroPower_NeedsASpaceOnTheBoard()
    {
        var game = Start();
        game.ReplaceHeroPower(game.P1(), TestCards.Database.Get("T_HP_RECRUIT"));
        for (var i = 0; i < 7; i++)
            game.PutOnBoard(game.P1(), TestCards.Mote);
        game.P1().SetMana(10);

        game.UseHeroPower().AssertFails("board is full");
        Assert.False(BrewStone.Engine.Hosting.GameView.Build(game, 0, false).Players[0].HeroPower.Usable);

        game.Destroy(game.P1().Board[0]);
        game.Settle();
        game.UseHeroPower().AssertOk();
    }

    [Fact]
    public void UnidentifiedCards_StayUnidentifiedDuringTheMulligan()
    {
        // The first player keeps a Mystery Box and replaces a Mote with another one.
        var deck = new[] { Card("T_MYSTERY"), TestCards.Mote, TestCards.Mote, Card("T_MYSTERY") }.Concat(TestGame.Motes(26));
        var seen = new List<string>();
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = TestCards.MageHero, Deck = deck.ToList() },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            ShuffleDecks = false,
            Cards = Cards,
            CoinId = TestCards.CoinId,
            Choices = new ScriptedChoices
            {
                OnMulligan = (player, hand) =>
                {
                    if (player.Index != 0)
                        return Array.Empty<int>();
                    seen.AddRange(hand.Select(c => c.Definition.Id));
                    return new[] { hand[1].Id };
                },
            },
        });
        game.Start();

        Assert.Equal(new[] { "T_MYSTERY", TestCards.Mote.Id, TestCards.Mote.Id }, seen);
        Assert.DoesNotContain(game.P1().Hand, c => c.Definition.Id == "T_MYSTERY");
        Assert.Equal(2, game.P1().Hand.Count(c => c.Definition.Id == "T_BOX_ARMOR"));
    }

    [Fact]
    public void WeaponThatKeepsEnchantments_KeepsThemWhenReturnedToHand()
    {
        var game = TestGame.Start(cards: Cards);
        game.P1().SetMana(10);
        game.Play(Card("T_BANE")).AssertOk();
        game.Play(Card("T_OIL")).AssertOk();
        var target = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Play(Card("T_RANG"), target).AssertOk();

        Assert.Null(game.P1().Weapon);
        var back = game.P1().Hand.Single(c => c.Definition.Id == "T_BANE");
        Assert.Equal(2, back.BuffAttack);
        game.PlayCard(back.Id, null, null).AssertOk();
        Assert.Equal(3, game.P1().Weapon!.Attack);
    }

    [Fact]
    public void ImmuneEnemies_CantBeTargetedOrAttacked()
    {
        var game = TestGame.Start(cards: Cards);
        var raider = game.PutOnBoard(game.P1(), TestCards.Footman);
        var guarded = game.PutOnBoard(game.P2(), TestCards.Footman);
        game.P2().Hero.IsImmune = true; // like after Ice Block on their turn
        guarded.IsImmune = true;

        Assert.DoesNotContain(game.P2().Hero, game.GetValidTargets(Flame, game.P1()));
        game.Play(Flame, game.P2().Hero).AssertFails("Immune");
        game.Attack(raider.Id, game.P2().Hero.Id).AssertFails("Immune");
        game.Attack(raider.Id, guarded.Id).AssertFails("Immune");

        // Your own Immune characters are still yours to target.
        game.P1().Hero.IsImmune = true;
        Assert.Contains(game.P1().Hero, game.GetValidTargets(Flame, game.P1()));
    }

    #endregion
}
