using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Hosting;

/// <summary>Plays for a player in a <see cref="GameSession"/>. Called on the session thread.</summary>
public interface IBot
{
    IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand);

    int Choose(Game game, Player player, ChoiceRequest request);

    /// <summary>The next thing to do on the bot's turn; <see cref="EndTurnCommand"/> when done.</summary>
    Command NextAction(Game game, Player player);
}

/// <summary>
/// A sparring partner for testing cards, not a real opponent: plays whatever it can afford
/// (most expensive first), uses its hero power, and attacks — taunts first, then mostly face.
/// It uses its own random numbers, so it doesn't change the game's random sequence.
/// </summary>
public sealed class SimpleBot : IBot
{
    private readonly Random _random;
    private readonly Dictionary<int, int> _tries = new();
    private int _turn = -1;

    public SimpleBot(int seed = 0) => _random = new Random(seed);

    public IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand) =>
        startingHand.Where(c => c.Definition.Cost > 3).Select(c => c.Id).ToList();

    public int Choose(Game game, Player player, ChoiceRequest request) => _random.Next(request.Options.Count);

    public Command NextAction(Game game, Player player)
    {
        if (_turn != game.Turn)
        {
            _turn = game.Turn;
            _tries.Clear();
        }

        // Every card, hero power and attacker gets a couple of tries a turn, so a card the
        // engine keeps refusing can't make the bot loop forever.
        bool Try(int id)
        {
            var tries = _tries.GetValueOrDefault(id);
            if (tries >= 2)
                return false;
            _tries[id] = tries + 1;
            return true;
        }

        foreach (var card in player.Hand.OrderByDescending(game.GetCost).ToList())
        {
            if (!game.CanPlayCard(card.Id) || _tries.GetValueOrDefault(card.Id) >= 2)
                continue;

            var (option, played) = PickOption(game, card.Definition, o => game.GetPlayTargeting(card.Id, o));
            if (played is null)
                continue;

            var targeting = game.GetPlayTargeting(card.Id, option);
            if (!targeting.IsPossible)
                continue;

            Try(card.Id);
            return new PlayCardCommand(card.Id, PickTarget(game, player, played, targeting), Option: option)
            {
                Player = player.Index,
            };
        }

        var power = player.HeroPower;
        if (!player.HeroPowerUsedThisTurn && power.Cost <= player.Mana && Try(-1))
        {
            var (option, played) = PickOption(game, power, game.GetHeroPowerTargeting);
            var targeting = game.GetHeroPowerTargeting(option);
            if (played is not null && targeting.IsPossible)
                return new HeroPowerCommand(PickTarget(game, player, played, targeting), option) { Player = player.Index };
        }

        foreach (var attacker in player.Characters.Where(c => c.CanAttack).ToList())
        {
            var targets = game.GetValidAttackTargets(attacker);
            if (targets.Count == 0 || !Try(attacker.Id))
                continue;

            var hero = targets.OfType<Hero>().FirstOrDefault();
            var minions = targets.OfType<Minion>().ToList();
            Character target = hero is not null && (minions.Count == 0 || _random.NextDouble() < 0.6)
                ? hero
                : minions[_random.Next(minions.Count)];
            return new AttackCommand(attacker.Id, target.Id) { Player = player.Index };
        }

        return new EndTurnCommand { Player = player.Index };
    }

    /// <summary>For Choose One cards: a random option that can be played. Returns what gets played.</summary>
    private (int? Option, CardDefinition? Played) PickOption(Game game, CardDefinition card, Func<int?, Targeting> targeting)
    {
        var options = game.GetOptions(card);
        if (options.Count == 0)
            return (null, card);

        var playable = Enumerable.Range(0, options.Count).Where(i => targeting(i).IsPossible).ToList();
        if (playable.Count == 0)
            return (null, null);

        var index = playable[_random.Next(playable.Count)];
        return (index, options[index]);
    }

    private int? PickTarget(Game game, Player player, CardDefinition played, Targeting targeting)
    {
        if (!targeting.TakesTarget || targeting.Targets.Count == 0)
            return null;

        var targets = targeting.Targets.Select(id => game.GetEntity<Character>(id)!).ToList();
        var friendly = targets.Where(t => t.Controller == player).ToList();
        var enemy = targets.Where(t => t.Controller != player).ToList();

        var helpful = played.OnPlay.FirstOrDefault() is HealEffect or BuffEffect or GiveKeywordsEffect
            or GiveDeathrattleEffect or GiveImmuneEffect or ReturnToHandEffect or SummonCopyEffect
            or TriggerDeathrattleEffect;
        var preferred = helpful ? friendly : enemy;
        if (helpful && preferred.Any(t => t.IsDamaged))
            preferred = preferred.Where(t => t.IsDamaged).ToList();

        var pool = preferred.Count > 0 ? preferred : targets;
        return pool[_random.Next(pool.Count)].Id;
    }
}
