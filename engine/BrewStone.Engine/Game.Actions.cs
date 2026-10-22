using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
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
        player.Mana -= GetCost(card);
        player.Hand.Remove(card);
        player.CardsPlayedThisTurn.Add(definition);
        Raise(new CardPlayed(player.Index, card.Id, definition.Id, target?.Id));

        // "Whenever you play a card" resolves before the card does.
        Fire(TriggerEvent.CardPlayed, card);
        ResolvePending();

        switch (definition.Type)
        {
            case CardType.Minion:
            {
                var boardPosition = Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count);
                var minion = SummonFromCard(card, boardPosition);
                RunEffects(definition.OnPlay, new EffectContext(this, player, minion, target));
                break;
            }
            case CardType.Weapon:
            {
                var weapon = EquipWeapon(card);
                RunEffects(definition.OnPlay, new EffectContext(this, player, weapon, target));
                break;
            }
            case CardType.Hero:
            {
                ReplaceHero(player, definition, setHealth: false);
                RunEffects(definition.OnPlay, new EffectContext(this, player, player.Hero, target));
                break;
            }
            case CardType.Spell:
            {
                player.SpellsCastThisGame++;
                // "Whenever you cast a spell" triggers resolve before the spell itself.
                Fire(TriggerEvent.SpellCast, card);
                ResolvePending();
                RunEffects(definition.OnPlay, new EffectContext(this, player, card, target));
                Fire(TriggerEvent.AfterSpellCast, card);
                break;
            }
            default:
                throw new InvalidOperationException($"Can't play a card of type {definition.Type}.");
        }

        Settle();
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
                { IsFrozen: true } => ActionResult.Fail("That character is frozen."),
                { Attack: <= 0 } => ActionResult.Fail("That character has no attack."),
                _ when attacker.AttacksThisTurn >= attacker.MaxAttacksPerTurn =>
                    ActionResult.Fail("That character has already attacked this turn."),
                Minion { IsSummoningSick: true } => ActionResult.Fail("That minion can't attack this turn."),
                _ => ActionResult.Fail("That character can't attack."),
            };
        }

        var defender = GetEntity<Character>(defenderId);
        if (defender is null || defender.Controller == CurrentPlayer || !IsInPlay(defender))
            return ActionResult.Fail("You can only attack enemy characters.");

        if (!GetValidAttackTargets(attacker).Contains(defender))
        {
            if (defender.HasStealth)
                return ActionResult.Fail("You can't attack a minion with Stealth.");

            return defender.Controller.Board.Any(m => m.HasTaunt && !m.HasStealth && !m.IsMortallyWounded)
                ? ActionResult.Fail("A minion with Taunt is in the way.")
                : ActionResult.Fail("Invalid attack target.");
        }

        attacker.AttacksThisTurn++;
        if (attacker is Minion { HasStealth: true } sneaky)
            RemoveStealth(sneaky);
        Raise(new AttackDeclared(attacker.Id, defender.Id));

        // "Whenever this attacks" resolves before combat. If that kills
        // the attacker or the defender, there's no combat.
        Fire(TriggerEvent.Attack, attacker);
        ResolvePending();
        if (attacker.IsMortallyWounded || defender.IsMortallyWounded || !IsInPlay(attacker) || !IsInPlay(defender))
        {
            Settle();
            return ActionResult.Ok();
        }

        // Combat damage is simultaneous: read both values before dealing any.
        // A defending hero deals no damage (weapons only count on your own turn).
        var damageToDefender = attacker.Attack;
        var damageToAttacker = defender is Hero ? 0 : defender.Attack;
        DealDamage(attacker, defender, damageToDefender);
        DealDamage(defender, attacker, damageToAttacker);

        if (attacker is Hero && attacker.Controller.Weapon is { } weapon)
            LoseDurability(weapon);

        Fire(TriggerEvent.AfterAttack, attacker);

        Settle();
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
        RunEffects(heroPower.OnPlay, new EffectContext(this, player, player.Hero, target) { IsHeroPower = true });

        Settle();
        return ActionResult.Ok();
    }

    public ActionResult EndTurn()
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var player = CurrentPlayer;
        FinishTurn(player);
        if (Phase == GamePhase.Playing)
            StartTurn(player.Opponent);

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

        if (definition.Type is CardType.HeroPower)
            return ActionResult.Fail("That card can't be played from hand.");
        if (GetCost(card) > player.Mana)
            return ActionResult.Fail("Not enough mana.");
        if (definition.Type == CardType.Minion && player.IsBoardFull)
            return ActionResult.Fail("Your board is full.");

        // Targeted spells need a target to exist; battlecries just fizzle without one.
        if (definition.Type == CardType.Spell
            && definition.Target != TargetType.None
            && GetValidTargets(definition, player).Count == 0)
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

        var validTargets = GetValidTargets(definition, controller);
        if (validTargets.Count == 0)
        {
            // A battlecry with nothing to target is simply skipped, like in Hearthstone.
            if (definition.Type is CardType.Minion or CardType.Weapon or CardType.Hero && targetId is null)
                return ActionResult.Ok();

            return ActionResult.Fail("There are no valid targets.");
        }

        if (targetId is null)
            return ActionResult.Fail("Choose a target.");

        target = validTargets.FirstOrDefault(c => c.Id == targetId);
        if (target is not null)
            return ActionResult.Ok();

        return GetEntity<Minion>(targetId.Value) is { HasStealth: true } stealthed && stealthed.Controller != controller
            ? ActionResult.Fail("You can't target a minion with Stealth.")
            : ActionResult.Fail("Invalid target.");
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

    private static void RunEffects(IReadOnlyList<EffectSpec> effects, EffectContext context)
    {
        foreach (var effect in effects)
            effect.Execute(context);
    }
}
