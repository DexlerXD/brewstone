using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine;

public sealed class Player
{
    public const int MaxHandSize = 10;
    public const int MaxBoardSize = 7;
    public const int MaxManaCrystals = 10;

    /// <summary>0 for the player who goes first, 1 for the second.</summary>
    public int Index { get; }

    public string Name { get; }

    internal List<Events.StartingHeroPowerChanged> StartingPowerChanges { get; } = new();

    public Hero Hero { get; internal set; } = null!;

    public Player Opponent { get; internal set; } = null!;

    /// <summary>Index 0 is the top of the deck.</summary>
    public List<Card> Deck { get; } = new();

    public List<Card> Hand { get; } = new();

    /// <summary>Minions in play, left to right.</summary>
    public List<Minion> Board { get; } = new();

    public Weapon? Weapon { get; internal set; }

    public int MaxMana { get; internal set; }

    /// <summary>Mana available to spend this turn.</summary>
    public int Mana { get; internal set; }

    /// <summary>Damage the next fatigue draw will deal, minus one.</summary>
    public int Fatigue { get; internal set; }

    public CardDefinition HeroPower { get; internal set; }

    public bool HeroPowerUsedThisTurn { get; internal set; }

    /// <summary>Cards played from hand during this turn, in order.</summary>
    public List<CardDefinition> CardsPlayedThisTurn { get; internal set; } = new();

    /// <summary>Cards played during this player's previous turn ("if you played an Elemental last turn").</summary>
    public List<CardDefinition> CardsPlayedLastTurn { get; internal set; } = new();

    /// <summary>Minions of this player that died this game, in order (Bloodreaver Gul'dan, N'Zoth).</summary>
    public List<CardDefinition> Graveyard { get; } = new();
    internal int GraveyardAtTurnStart { get; set; }

    /// <summary>Frozen Mech deaths with only the upgrades eligible for Magnetic resurrection.</summary>
    internal List<MechDeath> MechDeaths { get; } = new();

    /// <summary>Cards this player discarded this game (Cruel Dinomancer).</summary>
    public List<CardDefinition> Discarded { get; } = new();

    public int SpellsCastThisGame { get; internal set; }
    internal List<CardDefinition> OpeningHand { get; } = new();
    internal int ManaSpentOnSpells { get; set; }
    internal int HealthRestoredThisGame { get; set; }
    internal bool HeroImmuneUntilNextTurn { get; set; }
    internal int HeroPowerDamageThisGame { get; set; }
    internal int NextHeroPowerDamage { get; set; }
    internal bool NextHeroPowerFree { get; set; }
    public int SpellsCastThisTurn { get; internal set; }
    public int HeroDamageTakenThisTurn { get; internal set; }
    internal int NextSpellDamage { get; set; }
    internal bool NextSpellTwice { get; set; }
    internal IReadOnlyList<string> CyclingHeroPowers { get; set; } = Array.Empty<string>();
    internal int TemporaryManaCrystals { get; set; }

    /// <summary>Every spell this player cast this game, in order (Dragoncaller Alanna).</summary>
    public List<CardDefinition> SpellsCast { get; } = new();

    public int SecretsPlayedThisGame { get; internal set; }

    /// <summary>Every minion summoned for this player this game (Thing from Below counts Totems).</summary>
    public List<CardDefinition> MinionsSummonedThisGame { get; } = new();

    /// <summary>Mana crystals this player Overloaded this game (Snowfury Giant).</summary>
    public int OverloadedThisGame { get; internal set; }

    /// <summary>Every card this player played from hand this game (Obsidian Shard).</summary>
    public List<CardDefinition> CardsPlayedThisGame { get; } = new();

    /// <summary>Cards that go into the hand at the start of this player's next turn (Headcrack).</summary>
    public List<CardDefinition> CardsForNextTurn { get; } = new();

    /// <summary>
    /// Temporary cost changes for the player's next cards: "the next Secret you play this turn costs (0)"
    /// (Kirin Tor Mage), Preparation, Millhouse Manastorm.
    /// </summary>
    public List<CostEffect> CostEffects { get; } = new();

    /// <summary>Keywords this player's matching minions have for the rest of the game (Frost Lich Jaina).</summary>
    public List<(Cards.Effects.Filter Filter, Keyword Keywords)> GrantedKeywords { get; } = new();

    /// <summary>Active Secrets, hidden from the opponent (at most 5, no duplicates).</summary>
    public List<Card> Secrets { get; } = new();

    public const int MaxSecrets = 5;

    /// <summary>Overload from cards played this turn: locks that many crystals next turn.</summary>
    public int Overload { get; internal set; }

    /// <summary>Crystals locked this turn by last turn's Overload.</summary>
    public int LockedMana { get; internal set; }

    /// <summary>Jade Golems summoned so far; the next one is one bigger.</summary>
    public int JadeGolems { get; internal set; }

    /// <summary>Bonuses for C'Thun "wherever it is": they apply to every C'Thun of this player.</summary>
    public int CthunAttack { get; internal set; }

    public int CthunHealth { get; internal set; }

    public bool CthunTaunt { get; internal set; }

    /// <summary>The active Quest, if any; its progress is <see cref="Card.Progress"/>.</summary>
    public Card? Quest { get; internal set; }

    /// <summary>The hero took actual damage this turn, including damage to Armor.</summary>
    public bool HeroDamagedThisTurn { get; internal set; }

    /// <summary>The hero was healed this turn (Happy Ghoul).</summary>
    public bool HeroHealedThisTurn { get; internal set; }

    /// <summary>Rules that last until the end of the turn (Embrace the Shadow, Commanding Shout).</summary>
    public HashSet<PlayerFlag> TemporaryFlags { get; } = new();

    /// <summary>
    /// How many minions give the player each rule, as of the last aura update (other).
    /// Indexed by <see cref="PlayerFlag"/>.
    /// </summary>
    internal int[] AuraFlags { get; } = new int[Enum.GetValues<PlayerFlag>().Length];

    /// <summary>"This turn, whenever..." triggers (Stampede); they belong to the hero and end with the turn.</summary>
    public List<(TriggerSpec Trigger, long Order)> TurnTriggers { get; } = new();

    /// <summary>Turns this player takes again right after the current one (Time Warp).</summary>
    public int ExtraTurns { get; internal set; }

    /// <summary>Extra turns that start counting from this player's next turn (Temporus).</summary>
    public int DeferredExtraTurns { get; internal set; }

    /// <summary>The Hero Power costs this much for the rest of the game (Raza the Chained).</summary>
    public int? HeroPowerCost { get; internal set; }

    /// <summary>Cost of this instance of the Hero Power (Genn); lost when it is replaced.</summary>
    public int? CurrentHeroPowerCost { get; internal set; }

    /// <summary>"The next spell you cast this turn costs Health instead of Mana" (Cho'gall, Bloodbloom).</summary>
    public List<(Cards.Effects.Filter? Where, int Turn)> CostsHealth { get; } = new();

    /// <summary>Weapons this player had destroyed this game (Rummaging Kobold).</summary>
    public List<CardDefinition> DestroyedWeapons { get; } = new();

    /// <summary>Spells cast on this player's own minions this game (Lynessa Sunsorrow).</summary>
    public List<CardDefinition> SpellsCastOnOwnMinions { get; } = new();

    /// <summary>The next Battlecry this turn triggers twice (Murmuring Elemental): the turn it applies to.</summary>
    public int? DoubleBattlecryTurn { get; internal set; }

    /// <summary>Crystal Core: for the rest of the game this player's minions are 5/5.</summary>
    public bool MinionsAreFiveFive { get; internal set; }

    /// <summary>Crystal Core (nerfed): for the rest of the game this player's minions are 4/4.</summary>
    public bool MinionsAreFourFour { get; internal set; }

    /// <summary>The cards this player's deck started with (Curious Glimmerroot).</summary>
    public List<CardDefinition> StartingDeck { get; } = new();

    public bool IsBoardFull => Board.Count >= MaxBoardSize;

    public bool IsHandFull => Hand.Count >= MaxHandSize;

    /// <summary>Bonus damage for spells, from minions with Spell Damage.</summary>
    public int SpellDamage => Board.Sum(m => m.SpellDamage);

    /// <summary>The hero died: the player loses when the current action ends (Hearthstone's PLAYSTATE LOSING).</summary>
    public bool IsLosing { get; internal set; }

    /// <summary>The Hero Power's place in the order of play (for its triggers); new when it's replaced.</summary>
    public long HeroPowerOrder { get; internal set; }

    internal Player(int index, string name, CardDefinition heroPower)
    {
        Index = index;
        Name = name;
        HeroPower = heroPower;
    }

    /// <summary>Hero first, then minions left to right.</summary>
    public IEnumerable<Character> Characters
    {
        get
        {
            yield return Hero;
            foreach (var minion in Board)
                yield return minion;
        }
    }

    public override string ToString() => $"{Name} (P{Index + 1})";
}
