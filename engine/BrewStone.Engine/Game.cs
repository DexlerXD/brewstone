using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

public enum GamePhase
{
    NotStarted,
    Playing,
    Over,
}

/// <summary>
/// One game of BrewStone. Holds the whole state and is the only place
/// that changes it. Players interact through the action methods
/// (<see cref="PlayCard"/>, <see cref="Attack"/>, <see cref="UseHeroPower"/>,
/// <see cref="EndTurn"/>); everything that happens is reported in <see cref="Log"/>.
/// </summary>
public sealed partial class Game
{
    public const int StartingHandFirst = 3;
    public const int StartingHandSecond = 4;

    private readonly Dictionary<int, Entity> _entities = new();
    private readonly List<GameEvent> _log = new();
    private int _nextEntityId = 1;
    private int _nextPlayOrder;

    public IReadOnlyList<Player> Players { get; }

    public Player CurrentPlayer { get; private set; }

    /// <summary>Turn counter: 1 is the first player's first turn, 2 the second player's, ...</summary>
    public int Turn { get; private set; }

    public GamePhase Phase { get; private set; } = GamePhase.NotStarted;

    /// <summary>Set when the game is over; null with Phase == Over means a draw.</summary>
    public Player? Winner { get; private set; }

    public Rng Rng { get; }

    public ulong Seed { get; }

    public IReadOnlyList<GameEvent> Log => _log;

    /// <summary>Raised for every event, in order.</summary>
    public event Action<GameEvent>? EventRaised;

    public Game(GameSetup setup)
    {
        Seed = setup.Seed;
        Rng = new Rng(setup.Seed);

        var first = CreatePlayer(0, setup.First);
        var second = CreatePlayer(1, setup.Second);
        first.Opponent = second;
        second.Opponent = first;
        Players = new[] { first, second };
        CurrentPlayer = first;

        if (setup.ShuffleDecks)
        {
            Rng.Shuffle(first.Deck);
            Rng.Shuffle(second.Deck);
        }
    }

    private Player CreatePlayer(int index, PlayerSetup setup)
    {
        var player = new Player(index, setup.Name, setup.HeroPower);
        player.Hero = Register(new Hero(NextId(), player, setup.HeroName, setup.HeroHealth));

        foreach (var definition in setup.Deck)
            player.Deck.Add(Register(new Card(NextId(), definition, player)));

        return player;
    }

    /// <summary>
    /// Draws starting hands, gives The Coin to the second player and starts turn 1.
    /// (Mulligan is not implemented yet.)
    /// </summary>
    public void Start()
    {
        if (Phase != GamePhase.NotStarted)
            throw new InvalidOperationException("The game has already started.");

        Phase = GamePhase.Playing;
        Raise(new GameStarted(CurrentPlayer.Index, Seed));

        var (first, second) = (Players[0], Players[1]);
        for (var i = 0; i < StartingHandFirst; i++)
            DrawCard(first);
        for (var i = 0; i < StartingHandSecond; i++)
            DrawCard(second);
        AddToHand(second, BasicCards.TheCoin);

        StartTurn(first);
    }

    #region Lookup and queries

    public Entity? GetEntity(int id) => _entities.GetValueOrDefault(id);

    public T? GetEntity<T>(int id) where T : Entity => GetEntity(id) as T;

    /// <summary>Both heroes and all minions: P1 hero, P1 minions, P2 hero, P2 minions.</summary>
    public IEnumerable<Character> AllCharacters => Players.SelectMany(p => p.Characters);

    public IEnumerable<Minion> AllMinions => Players.SelectMany(p => p.Board);

    /// <summary>Characters a card with the given target type may target right now.</summary>
    public IReadOnlyList<Character> GetValidTargets(TargetType targetType, Player controller)
    {
        IEnumerable<Character> candidates = targetType switch
        {
            TargetType.None => Enumerable.Empty<Character>(),
            TargetType.AnyCharacter => AllCharacters,
            TargetType.AnyMinion => AllMinions,
            TargetType.EnemyCharacter => controller.Opponent.Characters,
            TargetType.EnemyMinion => controller.Opponent.Board,
            TargetType.FriendlyCharacter => controller.Characters,
            TargetType.FriendlyMinion => controller.Board,
            _ => throw new ArgumentOutOfRangeException(nameof(targetType)),
        };

        return candidates.Where(c => !c.IsMortallyWounded).ToList();
    }

    /// <summary>Characters the given attacker may attack right now (taunt applied).</summary>
    public IReadOnlyList<Character> GetValidAttackTargets(Character attacker)
    {
        var enemies = attacker.Controller.Opponent.Characters
            .Where(c => !c.IsMortallyWounded)
            .ToList();

        var taunts = enemies.Where(c => c.HasTaunt).ToList();
        return taunts.Count > 0 ? taunts : enemies;
    }

    #endregion

    #region Turn structure

    private void StartTurn(Player player)
    {
        CurrentPlayer = player;
        Turn++;

        player.MaxMana = Math.Min(player.MaxMana + 1, Player.MaxManaCrystals);
        player.Mana = player.MaxMana;
        player.HeroPowerUsedThisTurn = false;

        foreach (var character in player.Characters)
            character.AttacksThisTurn = 0;
        foreach (var minion in player.Board)
            minion.IsSummoningSick = false;

        Raise(new TurnStarted(player.Index, Turn));

        DrawCard(player);
        ProcessDeaths();
    }

    #endregion

    #region Internal helpers

    private int NextId() => _nextEntityId++;

    private T Register<T>(T entity) where T : Entity
    {
        _entities[entity.Id] = entity;
        return entity;
    }

    internal void Raise(GameEvent gameEvent)
    {
        _log.Add(gameEvent);
        EventRaised?.Invoke(gameEvent);
    }

    #endregion
}
