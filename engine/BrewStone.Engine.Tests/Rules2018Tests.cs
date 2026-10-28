using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Rules that changed in 2018 (rules summary for the Year of the Raven, V13–V16, B2): the same
/// interaction played by the rules of patch 10.0 and of a later patch.
/// </summary>
public class Rules2018Tests
{
    private static readonly CardDatabase Cards = TestCards.With("""
        // A Stealth minion that deals damage with its ability (Knife Juggler with Stealth).
        { "id": "V_SNEAK", "name": "Shadow Tosser", "type": "minion", "cost": 2, "attack": 1, "health": 3,
          "keywords": ["stealth"],
          "triggers": [ { "on": "spellCast", "effects": [ { "do": "damage", "amount": 1, "to": "enemyMinions" } ] } ] },
        { "id": "V_SPARK", "name": "Spark", "type": "spell", "cost": 0, "effects": [ { "do": "gainArmor", "amount": 1 } ] },
        { "id": "V_SHIELDED", "name": "Shielded Squire", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "keywords": ["divineShield"] },
        { "id": "V_WALL", "name": "Plain Wall", "type": "minion", "cost": 1, "attack": 0, "health": 5 },
        // Jungle Giants: after you summon a minion with 5 or more Attack, gain 1 Armor.
        { "id": "V_GIANTS", "name": "Giant Watcher", "type": "minion", "cost": 1, "attack": 0, "health": 5,
          "triggers": [ { "on": "minionSummoned", "scope": "otherFriendlyMinion", "where": { "minAttack": 5 },
                          "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
        { "id": "V_BRUTE", "name": "Brute", "type": "minion", "cost": 5, "attack": 5, "health": 5 },
        { "id": "V_FOUR", "name": "Four", "type": "minion", "cost": 4, "attack": 4, "health": 4 },
        // Faceless Manipulator.
        { "id": "V_FACELESS", "name": "Mimic", "type": "minion", "cost": 5, "attack": 3, "health": 3, "target": "anyMinion",
          "battlecry": [ { "do": "becomeCopy", "of": "target" } ] },
        // Dire Wolf Alpha.
        { "id": "V_ALPHA", "name": "Pack Leader", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "auras": [ { "attack": 1, "to": "adjacent" } ] },
        // Summons a 4/4 to its right (Azure Drake pulled in next to Dire Wolf Alpha).
        { "id": "V_CALLER", "name": "Caller", "type": "spell", "cost": 0, "effects": [ { "do": "summon", "card": "V_FOUR" } ] },
        // Shellshifter: Choose One — a 5/3 or a 3/5.
        { "id": "V_SHIFTER", "name": "Shapeshifter", "type": "minion", "cost": 4, "attack": 3, "health": 3,
          "chooseOne": ["V_SHIFTER_A", "V_SHIFTER_B"] },
        { "id": "V_SHIFTER_A", "name": "Fang Form", "type": "spell", "collectible": false,
          "effects": [ { "do": "transform", "card": "V_FANG", "to": "self" } ] },
        { "id": "V_SHIFTER_B", "name": "Horn Form", "type": "spell", "collectible": false,
          "effects": [ { "do": "transform", "card": "V_HORN", "to": "self" } ] },
        { "id": "V_FANG", "name": "Fang", "type": "minion", "cost": 4, "attack": 5, "health": 3, "collectible": false },
        { "id": "V_HORN", "name": "Horn", "type": "minion", "cost": 4, "attack": 3, "health": 5, "collectible": false }
        """);

    private static Game Start(string patch) =>
        TestGame.Start(cards: Cards, format: GameFormat.Parse($$"""{ "id": "p", "name": "P", "patch": "{{patch}}" }"""));

    private static CardDefinition Card(string id) => Cards.Get(id);

    // ---------- V13, B2: Stealth and damage from abilities ----------

    [Theory]
    [InlineData("10.0.0.22611", false)]
    [InlineData("11.0.0.23966", true)]
    public void V13_AbilityDamage_BreaksStealthOnlyBeforePatch11(string patch, bool keepsStealth)
    {
        var game = Start(patch);
        var sneak = game.PutOnBoard(game.P1(), Card("V_SNEAK"));
        game.PutOnBoard(game.P2(), Card("V_WALL"));

        game.Play(Card("V_SPARK")).AssertOk();

        Assert.Equal(keepsStealth, sneak.HasStealth);
    }

    [Theory]
    [InlineData("10.0.0.22611", false)]
    [InlineData("11.0.0.23966", true)]
    public void B2_DamageIntoDivineShield_StillBreaksStealthBeforePatch11(string patch, bool keepsStealth)
    {
        var game = Start(patch);
        var sneak = game.PutOnBoard(game.P1(), Card("V_SNEAK"));
        var squire = game.PutOnBoard(game.P2(), Card("V_SHIELDED"));

        game.Play(Card("V_SPARK")).AssertOk();

        Assert.False(squire.HasKeyword(Keyword.DivineShield));
        Assert.Equal(keepsStealth, sneak.HasStealth);
    }

    // ---------- V15: play and summon triggers see the stats as summoned ----------

    [Theory]
    [InlineData("10.0.0.22611", 1)]
    [InlineData("11.2.0.24769", 0)]
    public void V15_CopyOfABigMinion_CountsAsBigOnlyBeforePatch11_2(string patch, int armor)
    {
        var game = Start(patch);
        game.PutOnBoard(game.P1(), Card("V_GIANTS"));
        var brute = game.PutOnBoard(game.P2(), Card("V_BRUTE"));

        game.Play(Card("V_FACELESS"), brute).AssertOk();

        Assert.Equal(5, game.P1().Board.Last().Attack);
        Assert.Equal(armor, game.P1().Hero.Armor);
    }

    [Theory]
    [InlineData("10.0.0.22611", 1)]
    [InlineData("11.2.0.24769", 0)]
    public void V15_AuraOnASummonedMinion_CountsOnlyBeforePatch11_2(string patch, int armor)
    {
        var game = Start(patch);
        game.PutOnBoard(game.P1(), Card("V_GIANTS"));
        game.PutOnBoard(game.P1(), Card("V_ALPHA"));

        game.Play(Card("V_CALLER")).AssertOk();

        Assert.Equal(5, game.P1().Board.Last().Attack);
        Assert.Equal(armor, game.P1().Hero.Armor);
    }

    // ---------- V16: a Choose One form counts as the form ----------

    [Theory]
    [InlineData("10.0.0.22611", 0)]
    [InlineData("11.2.0.24769", 1)]
    public void V16_ChooseOneForm_CountsAsTheFormFromPatch11_2(string patch, int armor)
    {
        var game = Start(patch);
        game.PutOnBoard(game.P1(), Card("V_GIANTS"));
        var card = game.Give(game.P1(), Card("V_SHIFTER"));
        game.P1().Mana = 10;

        game.PlayCard(card.Id, option: 0).AssertOk();

        Assert.Equal("V_FANG", game.P1().Board.Last().Definition.Id);
        Assert.Equal(armor, game.P1().Hero.Armor);
    }
}
