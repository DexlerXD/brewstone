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

    /// <summary>Cards this player discarded this game (Cruel Dinomancer).</summary>
    public List<CardDefinition> Discarded { get; } = new();

    public int SpellsCastThisGame { get; internal set; }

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

    public bool IsBoardFull => Board.Count >= MaxBoardSize;

    public bool IsHandFull => Hand.Count >= MaxHandSize;

    /// <summary>Bonus damage for spells, from minions with Spell Damage.</summary>
    public int SpellDamage => Board.Sum(m => m.SpellDamage);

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
