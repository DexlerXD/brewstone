using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards;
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
    private readonly CardDefinition _coin;
    private int _nextEntityId = 1;
    private long _nextOrder;

    /// <summary>The effects running right now, innermost on top: where enchantments come from.</summary>
    internal Stack<EffectContext> EffectSources { get; } = new();

    /// <summary>Above 0 while a spell cast by an effect resolves (Yogg-Saron): choices are random.</summary>
    private int _randomChoices;

    /// <summary>Starting hands are being drawn and mulliganed: cards don't change in hand yet.</summary>
    private bool _choosingStartingHands;

    public IReadOnlyList<Player> Players { get; }

    public Player CurrentPlayer { get; private set; }

    /// <summary>Turn counter: 1 is the first player's first turn, 2 the second player's, ...</summary>
    public int Turn { get; private set; }

    public GamePhase Phase { get; private set; } = GamePhase.NotStarted;

    /// <summary>Set when the game is over; null with Phase == Over means a draw.</summary>
    public Player? Winner { get; private set; }

    public Rng Rng { get; }

    /// <summary>
    /// When both players' triggers answer the same event, all of this player's resolve first
    /// (see <see cref="GameSetup.DominantPlayer"/>). Fixed for the whole game.
    /// </summary>
    public Player DominantPlayer { get; }

    /// <summary>Who makes the players' decisions (mulligan, Discover...).</summary>
    public IPlayerChoices Choices { get; }

    public ulong Seed { get; }

    /// <summary>Cards effects can create (tokens, totems, The Coin).</summary>
    public CardDatabase Cards { get; }

    /// <summary>Format random cards are drawn from; null means any card.</summary>
    public Decks.GameFormat? Format { get; }

    /// <summary>The Hearthstone rules of the format's patch, for rules that changed over time.</summary>
    public RuleSet Rules { get; }

    public IReadOnlyList<GameEvent> Log => _log;

    /// <summary>Raised for every event, in order.</summary>
    public event Action<GameEvent>? EventRaised;

    public Game(GameSetup setup)
    {
        Seed = setup.Seed;
        Rng = new Rng(setup.Seed);
        Cards = setup.Cards;
        Format = setup.Format;
        Rules = setup.Rules ?? setup.Format?.Rules ?? RuleSet.Default;
        if (setup.Format is { } format)
            CheckCardsFitFormat(Cards, format);
        Choices = setup.Choices;
        _coin = Cards.Get(setup.CoinId);

        var first = CreatePlayer(0, setup.First);
        var second = CreatePlayer(1, setup.Second);
        first.Opponent = second;
        second.Opponent = first;
        Players = new[] { first, second };
        CurrentPlayer = first;

        // Picked with its own generator, so the game's random numbers stay the same as before.
        var dominant = setup.DominantPlayer ?? (int)(new Rng(setup.Seed ^ 0xD0_4A_17_A9_7E_00_00_01UL).NextULong() & 1);
        if (dominant is not (0 or 1))
            throw new ArgumentException("DominantPlayer must be 0 or 1.", nameof(setup));
        DominantPlayer = Players[dominant];

        // Heroes are older than everything else; the dominant player's hero is the oldest.
        foreach (var player in new[] { DominantPlayer, DominantPlayer.Opponent })
            player.Hero.Order = NextOrder();
        foreach (var player in new[] { DominantPlayer, DominantPlayer.Opponent })
            player.HeroPowerOrder = NextOrder();

        if (setup.ShuffleDecks)
        {
            Rng.Shuffle(first.Deck);
            Rng.Shuffle(second.Deck);
        }
    }

    /// <summary>
    /// A format's cards work as in its patch and are printed as in its build: playing it with
    /// another patch's behaviour or another build's data would quietly use the wrong cards.
    /// </summary>
    private static void CheckCardsFitFormat(CardDatabase cards, Decks.GameFormat format)
    {
        var patch = RuleSet.ParsePatch(format.Patch);
        if (cards.Patch is { } cardsPatch && cardsPatch != patch)
        {
            throw new ArgumentException(
                $"The cards are loaded for patch {cardsPatch}, but format '{format.Id}' is from patch {format.Patch}. "
                + "Load them with CardDatabase.ForFormat.", "setup");
        }

        if (cards.DataBuild is { } dataBuild && format.Build is { } build && dataBuild != build)
        {
            throw new ArgumentException(
                $"The card data is from build {dataBuild}, but format '{format.Id}' needs build {build} "
                + $"(import --build {build}).", "setup");
        }
    }

    private Player CreatePlayer(int index, PlayerSetup setup)
    {
        if (setup.Deck.FirstOrDefault(c => c.StartingDeckPool is not null)?.StartingDeckPool is { } pool)
            setup = Decks.StartingDeckPool.Get(pool).Choose(setup, Cards, Rng);
        var heroCard = setup.Hero;
        if (heroCard.IsAwaitingData || setup.Deck.Any(c => c.IsAwaitingData))
        {
            throw new ArgumentException(
                $"Card data isn't loaded. Import it from HearthstoneJSON (import --build {(Format ?? Decks.GameFormat.Default).Build}) "
                + "and apply it with CardDatabase.WithCardData (--data in the CLI).", nameof(setup));
        }

        if (heroCard.Type != CardType.Hero)
            throw new ArgumentException($"'{heroCard.Id}' is not a hero card.", nameof(setup));
        if (heroCard.HeroPowerId is null || !Cards.TryGet(heroCard.HeroPowerId, out var heroPower))
            throw new ArgumentException($"Hero '{heroCard.Name}' has no hero power implemented.", nameof(setup));

        var notImplemented = setup.Deck.Where(c => !c.IsImplemented).Select(c => c.Name).Distinct().ToList();
        if (notImplemented.Count > 0)
        {
            throw new ArgumentException(
                $"{setup.Name}'s deck has cards that aren't implemented yet: {string.Join(", ", notImplemented)}.",
                nameof(setup));
        }

        var player = new Player(index, setup.Name, heroPower);
        player.Hero = Register(new Hero(NextId(), player, heroCard));

        foreach (var definition in setup.Deck)
        {
            player.Deck.Add(Register(new Card(NextId(), definition, player) { StartedInDeck = true }));
            player.StartingDeck.Add(definition);
        }

        return player;
    }

    /// <summary>Whether starting power changes are still hidden for the mulligan presentation.</summary>
    public bool StartingPowerChangesPending { get; private set; }

    /// <summary>
    /// Draws starting hands, lets both players mulligan (through <see cref="Choices"/>),
    /// gives The Coin to the second player and starts turn 1.
    /// </summary>
    public void Start()
    {
        if (Phase != GamePhase.NotStarted)
            throw new InvalidOperationException("The game has already started.");

        Phase = GamePhase.Playing;
        Raise(new GameStarted(CurrentPlayer.Index, Seed));

        var (first, second) = (Players[0], Players[1]);

        StartingPowerChangesPending = true;
        // "When the game starts" (Prince Malchezaar).
        foreach (var player in Players)
        {
            foreach (var card in player.Deck.Where(c => c.Definition.StartOfGame.Count > 0).ToList())
            {
                var before = player.HeroPower.Id;
                var cost = GetHeroPowerCost(player);
                RunEffects(card.Definition.StartOfGame, new EffectContext(this, player, card, Target: null));
                if (before != player.HeroPower.Id || cost != GetHeroPowerCost(player))
                    player.StartingPowerChanges.Add(new StartingHeroPowerChanged(player.Index, card.Definition.Id,
                        before, cost, player.HeroPower.Id, GetHeroPowerCost(player)));
            }
        }

        // Quests always start in the opening hand (they can still be mulliganed away).
        foreach (var player in Players)
        {
            foreach (var quest in player.Deck.Where(c => c.Definition.Quest is not null).Reverse().ToList())
            {
                player.Deck.Remove(quest);
                player.Deck.Insert(0, quest);
            }
        }

        _choosingStartingHands = true;
        for (var i = 0; i < StartingHandFirst; i++)
            DrawCard(first);
        for (var i = 0; i < StartingHandSecond; i++)
            DrawCard(second);

        // Both players choose at the same time, like in Hearthstone.
        var replace = Choices.MulliganAll(this, Players);
        Mulligan(first, replace[0]);
        Mulligan(second, replace[1]);
        _choosingStartingHands = false;

        // Unidentified cards in the kept hand become what they are only now.
        foreach (var player in Players)
        {
            foreach (var card in player.Hand.ToList())
                Identify(card);
        }

        foreach (var player in Players)
            player.OpeningHand.AddRange(player.Hand.Select(c => c.Definition));
        AddToHand(second, _coin);
        StartingPowerChangesPending = false;
        foreach (var player in Players)
        foreach (var change in player.StartingPowerChanges)
            Raise(change);

        StartTurn(first);
    }

    /// <summary>
    /// Replaces the chosen starting cards: new cards are drawn first, then the old ones
    /// are shuffled back, so you never get the same card back.
    /// </summary>
    private void Mulligan(Player player, IReadOnlyCollection<int> replace)
    {
        var chosen = replace.ToHashSet();
        var replaced = player.Hand.Where(c => chosen.Contains(c.Id)).ToList();

        foreach (var card in replaced)
        {
            if (player.Deck.Count == 0)
                break;

            var index = player.Hand.IndexOf(card);
            var replacement = player.Deck[0];
            player.Deck.RemoveAt(0);
            player.Hand[index] = replacement;
            Raise(new CardDrawn(player.Index, replacement.Id, replacement.Definition.Id));
        }

        var putBack = replaced.Where(c => !player.Hand.Contains(c)).ToList();
        foreach (var card in putBack)
            player.Deck.Insert(Rng.Next(player.Deck.Count + 1), card);

        Raise(new MulliganDone(player.Index, putBack.Select(c => c.Id).ToList()));
    }

    /// <summary>Asks the player to pick one of the options and logs the answer.</summary>
    internal CardDefinition Choose(Player player, ChoiceRequest request)
    {
        if (request.Options.Count == 1)
            return request.Options[0];

        var chosen = _randomChoices > 0 ? Rng.Next(request.Options.Count) : Choices.Choose(this, player, request);
        if (chosen < 0 || chosen >= request.Options.Count)
            chosen = 0;

        Raise(new ChoiceMade(player.Index, request.Kind, request.Options.Select(o => o.Id).ToList(), chosen));
        return request.Options[chosen];
    }

    #region Lookup and queries

    public Entity? GetEntity(int id) => _entities.GetValueOrDefault(id);

    public T? GetEntity<T>(int id) where T : Entity => GetEntity(id) as T;

    /// <summary>Both heroes and all minions: P1 hero, P1 minions, P2 hero, P2 minions.</summary>
    public IEnumerable<Character> AllCharacters => Players.SelectMany(p => p.Characters);

    public IEnumerable<Minion> AllMinions => Players.SelectMany(p => p.Board);

    /// <summary>
    /// Characters a card with the given target type may target right now.
    /// Enemy characters with Stealth or Immune (Ice Block) can't be targeted.
    /// </summary>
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

        return candidates
            .Where(c => !c.IsMortallyWounded && c is not Minion { IsDormant: true })
            .Where(c => c.Controller == controller || (!c.HasStealth && !c.IsImmune))
            .ToList();
    }

    /// <summary>
    /// Valid targets for a specific card: its target type, its target filter, and
    /// Elusive minions can't be targeted by spells or hero powers.
    /// </summary>
    public IReadOnlyList<Character> GetValidTargets(CardDefinition card, Player controller)
    {
        if (card.TargetIf is { } condition && !condition.IsMet(new EffectContext(this, controller, controller.Hero, Target: null)))
            return Array.Empty<Character>();

        var targets = GetValidTargets(card.Target, controller);
        var isSpellLike = card.Type is CardType.Spell or CardType.HeroPower;

        if (card.TargetFilter is null && !isSpellLike)
            return targets;

        return targets
            .Where(c => card.TargetFilter is null || card.TargetFilter.Matches(c))
            .Where(c => !isSpellLike || c is not Minion minion || !minion.HasKeyword(Keyword.Elusive))
            .Where(c => !isSpellLike || c is not Minion { Definition.ElusiveToEnemies: true, IsSilenced: false } || c.Controller == controller)
            .Where(c => !isSpellLike || c is not Hero hero || !HasFlag(hero.Controller, PlayerFlag.HeroElusive))
            .ToList();
    }

    /// <summary>Characters the given attacker may attack right now (taunt and stealth applied).</summary>
    public IReadOnlyList<Character> GetValidAttackTargets(Character attacker)
    {
        var enemies = attacker.Controller.Opponent.Characters
            .Where(c => !c.IsMortallyWounded && !c.HasStealth && !c.IsImmune && c is not Minion { IsDormant: true })
            .Where(c => c is not Hero || attacker is not Minion { CantAttackHeroesThisTurn: true })
            .Where(c => c is not Hero || attacker is not Minion { IsSummoningSick: true } m
                || !m.HasKeyword(Keyword.Rush) || m.HasKeyword(Keyword.Charge))
            .Where(c => c is not Hero || attacker is not Hero { Controller.Weapon.Definition.CantAttackHeroes: true })
            .ToList();

        var taunts = enemies.Where(c => c.HasTaunt).ToList();
        return taunts.Count > 0 ? taunts : enemies;
    }

    #endregion

    #region Turn structure

    private void StartTurn(Player player)
    {
        player.HeroImmuneUntilNextTurn = false;
        foreach (var owner in Players)
            owner.GraveyardAtTurnStart = owner.Graveyard.Count;

        CurrentPlayer = player;
        Turn++;
        foreach (var minion in AllMinions.ToList())
        foreach (var expired in minion.Enchantments.Where(e => e.ExpiresAtStartOf == player.Index).ToList())
        {
            var attack = expired.Attack * expired.Count;
            minion.BuffAttack -= attack;
            minion.Enchantments.Remove(expired);
            if (expired.Keywords != Keyword.None)
            {
                var stealthed = minion.HasStealth;
                minion.Keywords &= ~expired.Keywords;
                if (stealthed && !minion.HasStealth) Raise(new StealthLost(minion.Id));
            }
            Raise(new CharacterBuffed(minion.Id, -attack, 0, false));
        }
        foreach (var each in Players)
        {
            each.HeroDamagedThisTurn = false;
            each.HeroDamageTakenThisTurn = 0;
            each.SpellsCastThisTurn = 0;
        }

        player.MaxMana = Math.Min(player.MaxMana + 1, Player.MaxManaCrystals);
        player.LockedMana = Math.Min(player.Overload, player.MaxMana);
        player.Overload = 0;
        player.Mana = player.MaxMana - player.LockedMana;
        player.HeroPowerUsedThisTurn = false;
        player.CardsPlayedLastTurn = player.CardsPlayedThisTurn;
        player.CardsPlayedThisTurn = new List<CardDefinition>();

        player.Hero.ExtraAttacksThisTurn = 0;
        foreach (var character in player.Characters)
            character.AttacksThisTurn = 0;
        foreach (var minion in player.Board)
            minion.IsSummoningSick = false;
        player.HeroHealedThisTurn = false;
        player.ExtraTurns += player.DeferredExtraTurns;
        player.DeferredExtraTurns = 0;
        if (player.Hero.IsStealthed)
        {
            player.Hero.IsStealthed = false;
            Raise(new StealthLost(player.Hero.Id));
        }

        Raise(new TurnStarted(player.Index, Turn));
        RefreshAuras();

        // Embrace Darkness: minions marked last turn change sides now.
        foreach (var stolen in AllMinions.Where(m => m.StolenAtTurnStartBy == player).ToList())
        {
            stolen.StolenAtTurnStartBy = null;
            ChangeControl(stolen, player);
        }

        ShiftCardsInHand(player);
        CycleHeroPower(player);

        // Corruption and the like: "at the start of your turn, destroy it".
        foreach (var doomed in AllMinions.Where(m => m.DestroyAtTurnStartOf == player))
            Destroy(doomed);
        Fire(TriggerEvent.TurnStart, player.Hero);
        Settle();

        if (Phase != GamePhase.Playing)
            return;

        DrawCard(player);
        foreach (var delayed in player.CardsForNextTurn.ToList())
            AddToHand(player, delayed);
        player.CardsForNextTurn.Clear();
        Settle();
    }

    private void FinishTurn(Player player)
    {
        Raise(new TurnEnded(player.Index));
        Fire(TriggerEvent.TurnEnd, player.Hero);
        Settle();

        if (Phase != GamePhase.Playing)
            return;

        foreach (var each in Players)
        foreach (var discard in each.Hand.Where(c => c.DiscardAtTurnEndOf == player.Index).ToList())
            DiscardCard(discard);
        Settle();

        // "This turn" bonuses wear off for everyone.
        foreach (var character in AllCharacters.Where(c => c.TemporaryAttack != 0))
            character.TemporaryAttack = 0;
        foreach (var character in AllCharacters)
            character.Enchantments.RemoveAll(e => e.ThisTurn);
        foreach (var character in AllCharacters.Where(c => c.IsImmune))
            character.IsImmune = false;
        foreach (var minion in AllMinions)
        {
            minion.CantAttackHeroesThisTurn = false;
            minion.SummonedThisTurn = false;
        }
        foreach (var each in Players)
        {
            if (each.Weapon is { } weapon)
            {
                weapon.TemporaryWeaponKeywords = Keyword.None;
                weapon.Enchantments.RemoveAll(e => e.ThisTurn);
            }
            // Kingsbane can be back in hand or deck when the turn ends.
            foreach (var card in each.Hand.Concat(each.Deck))
            {
                if (card.TemporaryWeaponKeywords == Keyword.None)
                    continue;
                card.TemporaryWeaponKeywords = Keyword.None;
                card.Enchantments.RemoveAll(e => e.ThisTurn);
            }
            each.TemporaryFlags.Clear();
            each.TurnTriggers.Clear();
            each.NextSpellDamage = 0;
            each.NextHeroPowerDamage = 0;
            each.NextHeroPowerFree = false;
            each.NextSpellTwice = false;
            each.MaxMana = Math.Max(0, each.MaxMana - each.TemporaryManaCrystals);
            each.TemporaryManaCrystals = 0;
            each.Mana = Math.Min(each.Mana, each.MaxMana);
        }

        foreach (var expired in player.Hand.Where(c => c.ExpiresAtTurnEnd).ToList())
        {
            player.Hand.Remove(expired);
            Raise(new CardExpired(player.Index, expired.Id, expired.Definition.Id));
        }

        MinionsDiedThisTurn = 0;
        foreach (var borrowed in AllMinions.Where(m => m.ReturnAtTurnEndTo is not null).ToList())
            ChangeControl(borrowed, borrowed.ReturnAtTurnEndTo!);
        Settle();

        // Characters thaw at the end of their controller's turn, unless they were
        // frozen this turn before getting the chance to attack.
        foreach (var character in player.Characters.Where(c => c.IsFrozen))
        {
            if (character.FrozenOnTurn < Turn || character.AttacksThisTurn > 0)
            {
                character.IsFrozen = false;
                Raise(new CharacterThawed(character.Id));
            }
        }
    }

    #endregion

    #region Internal helpers

    private int NextId() => _nextEntityId++;

    /// <summary>The next place in the order of play, for something entering play now.</summary>
    internal long NextOrder() => ++_nextOrder;

    private T Register<T>(T entity) where T : Entity
    {
        _entities[entity.Id] = entity;
        if (entity is Card card)
            ApplyCthunBonuses(card);
        return entity;
    }

    internal void Raise(GameEvent gameEvent)
    {
        _log.Add(gameEvent);
        EventRaised?.Invoke(gameEvent);
    }

    #endregion
}
