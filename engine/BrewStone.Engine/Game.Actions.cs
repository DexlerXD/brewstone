using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Player actions. Each one validates everything first and only then
/// changes state, so a failed action leaves the game untouched.
/// </summary>
public sealed partial class Game
{
    /// <summary>
    /// Plays a card from the current player's hand.
    /// </summary>
    /// <param name="cardId">Id of the card in hand.</param>
    /// <param name="targetId">Target for a spell or battlecry, if it needs one.</param>
    /// <param name="position">Board position for a minion (0 = leftmost). Defaults to rightmost.</param>
    public ActionResult PlayCard(int cardId, int? targetId = null, int? position = null)
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var player = CurrentPlayer;
        var card = player.Hand.FirstOrDefault(c => c.Id == cardId);
        if (card is null)
            return ActionResult.Fail("That card is not in your hand.");

        var check = CheckPlayable(card);
        if (!check.Success)
            return check;

        var definition = card.Definition;
        var targetCheck = ResolveTarget(definition, player, targetId, out var target);
        if (!targetCheck.Success)
            return targetCheck;

        // Everything is valid: commit.
        player.Mana -= card.Cost;
        player.Hand.Remove(card);
        Raise(new CardPlayed(player.Index, card.Id, definition.Id, target?.Id));

        if (definition.Type == CardType.Minion)
        {
            var boardPosition = Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count);
            var minion = SummonFromCard(card, boardPosition);
            definition.OnPlay?.Invoke(new EffectContext(this, player, minion, target));
        }
        else
        {
            definition.OnPlay?.Invoke(new EffectContext(this, player, card, target));
        }

        ProcessDeaths();
        return ActionResult.Ok();
    }

    /// <summary>Attacks an enemy character with one of the current player's characters.</summary>
    public ActionResult Attack(int attackerId, int defenderId)
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var attacker = GetEntity<Character>(attackerId);
        if (attacker is null || attacker.Controller != CurrentPlayer || !IsInPlay(attacker))
            return ActionResult.Fail("Choose one of your characters to attack with.");

        if (!attacker.CanAttack)
        {
            return attacker switch
            {
                { Attack: <= 0 } => ActionResult.Fail("That character has no attack."),
                { AttacksThisTurn: > 0 } => ActionResult.Fail("That character has already attacked this turn."),
                Minion { IsSummoningSick: true } => ActionResult.Fail("That minion can't attack this turn."),
                _ => ActionResult.Fail("That character can't attack."),
            };
        }

        var defender = GetEntity<Character>(defenderId);
        if (defender is null || defender.Controller == CurrentPlayer || !IsInPlay(defender))
            return ActionResult.Fail("You can only attack enemy characters.");

        if (!GetValidAttackTargets(attacker).Contains(defender))
        {
            return defender.Controller.Board.Any(m => m.HasTaunt && !m.IsMortallyWounded)
                ? ActionResult.Fail("A minion with Taunt is in the way.")
                : ActionResult.Fail("Invalid attack target.");
        }

        attacker.AttacksThisTurn++;
        Raise(new AttackDeclared(attacker.Id, defender.Id));

        // Combat damage is simultaneous: read both values before dealing any.
        // A defending hero has 0 attack (weapons only count on your own turn).
        var damageToDefender = attacker.Attack;
        var damageToAttacker = defender is Hero ? 0 : defender.Attack;
        DealDamage(attacker, defender, damageToDefender);
        DealDamage(defender, attacker, damageToAttacker);

        ProcessDeaths();
        return ActionResult.Ok();
    }

    public ActionResult UseHeroPower(int? targetId = null)
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var player = CurrentPlayer;
        var heroPower = player.HeroPower;

        if (player.HeroPowerUsedThisTurn)
            return ActionResult.Fail("You have already used your Hero Power this turn.");
        if (heroPower.Cost > player.Mana)
            return ActionResult.Fail("Not enough mana.");

        var targetCheck = ResolveTarget(heroPower, player, targetId, out var target);
        if (!targetCheck.Success)
            return targetCheck;

        player.Mana -= heroPower.Cost;
        player.HeroPowerUsedThisTurn = true;
        Raise(new HeroPowerUsed(player.Index, heroPower.Id, target?.Id));
        heroPower.OnPlay?.Invoke(new EffectContext(this, player, player.Hero, target));

        ProcessDeaths();
        return ActionResult.Ok();
    }

    public ActionResult EndTurn()
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        Raise(new TurnEnded(CurrentPlayer.Index));
        StartTurn(CurrentPlayer.Opponent);
        return ActionResult.Ok();
    }

    /// <summary>
    /// Whether the card could be played right now, ignoring target choice.
    /// Handy for highlighting playable cards in the UI.
    /// </summary>
    public bool CanPlayCard(int cardId)
    {
        if (Phase != GamePhase.Playing)
            return false;

        var card = CurrentPlayer.Hand.FirstOrDefault(c => c.Id == cardId);
        return card is not null && CheckPlayable(card).Success;
    }

    private ActionResult CheckPlayable(Card card)
    {
        var player = card.Owner;
        var definition = card.Definition;

        if (definition.Type == CardType.HeroPower)
            return ActionResult.Fail("Hero Powers can't be played from hand.");
        if (card.Cost > player.Mana)
            return ActionResult.Fail("Not enough mana.");
        if (definition.Type == CardType.Minion && player.IsBoardFull)
            return ActionResult.Fail("Your board is full.");

        // Targeted spells need a target to exist; battlecries just fizzle without one.
        if (definition.Type != CardType.Minion
            && definition.Target != TargetType.None
            && GetValidTargets(definition.Target, player).Count == 0)
            return ActionResult.Fail("There are no valid targets.");

        return ActionResult.Ok();
    }

    private ActionResult ResolveTarget(CardDefinition definition, Player controller, int? targetId, out Character? target)
    {
        target = null;

        if (definition.Target == TargetType.None)
        {
            return targetId is null
                ? ActionResult.Ok()
                : ActionResult.Fail("This card doesn't take a target.");
        }

        var validTargets = GetValidTargets(definition.Target, controller);
        if (validTargets.Count == 0)
        {
            // A battlecry with nothing to target is simply skipped, like in Hearthstone.
            if (definition.Type == CardType.Minion && targetId is null)
                return ActionResult.Ok();

            return ActionResult.Fail("There are no valid targets.");
        }

        if (targetId is null)
            return ActionResult.Fail("Choose a target.");

        target = validTargets.FirstOrDefault(c => c.Id == targetId);
        return target is null
            ? ActionResult.Fail("Invalid target.")
            : ActionResult.Ok();
    }

    private bool IsPlaying(out ActionResult failure)
    {
        failure = Phase switch
        {
            GamePhase.NotStarted => ActionResult.Fail("The game hasn't started yet."),
            GamePhase.Over => ActionResult.Fail("The game is over."),
            _ => default,
        };
        return Phase == GamePhase.Playing;
    }

    private static bool IsInPlay(Character character) => character switch
    {
        Hero hero => hero.Controller.Hero == hero,
        Minion minion => minion.Controller.Board.Contains(minion),
        _ => false,
    };
}
