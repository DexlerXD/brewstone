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
    /// What play and summon triggers see of a minion that its own Battlecry transformed. Faceless
    /// Manipulator: from patch 11.2 the card it was in hand (V15), before that the copy. A Choose One
    /// form (Shellshifter): from patch 11.2 the form, as if it entered play as it; before that the
    /// card it was in hand (V16).
    /// </summary>
    private void SeenAsSummoned(Minion played, Minion became, bool choseForm)
    {
        if (choseForm && Rules.ChooseOneTransformsBeforePlay)
            became.SummonStats = (became.Definition.Attack, became.Definition.Health); // the form, without auras
        else
            became.SummonStats = played.SummonStats;
        became.AlwaysSeenAsSummoned = choseForm;
    }

    /// <summary>
    /// Plays a card from the current player's hand.
    /// </summary>
    /// <param name="cardId">Id of the card in hand.</param>
    /// <param name="targetId">Target for a spell or battlecry, if it needs one.</param>
    /// <param name="position">Board position for a minion (0 = leftmost). Defaults to rightmost.</param>
    /// <param name="option">For Choose One cards: index of the chosen option in <see cref="CardDefinition.ChooseOne"/>.</param>
    /// <param name="magnetize">Fuse with the Mech at the specified index instead of summoning into that gap.</param>
    public ActionResult PlayCard(int cardId, int? targetId = null, int? position = null, int? option = null, bool magnetize = false)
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

        Minion? magnetizeTarget = null;
        if (magnetize)
        {
            var targetPosition = position ?? player.Board.Count - 1;
            if (!CanMagnetize(card) || targetPosition < 0 || targetPosition >= player.Board.Count
                || !IsMagneticTarget(player.Board[targetPosition]))
                return ActionResult.Fail("Cannot magnetize: no valid Mech target at that position.");

            magnetizeTarget = player.Board[targetPosition];
        }

        var definition = card.Definition;
        var played = definition;
        Character? target = null;
        if (!magnetize)
        {
            var optionCheck = ResolveOption(definition, ChoosesBoth(player) ? null : option, out played, player);
            if (!optionCheck.Success)
                return optionCheck;

            var targetCheck = ResolveTarget(played, player, targetId, out target, card);
            if (!targetCheck.Success)
                return targetCheck;
            target = RandomizeTarget(played, player, target);
        }

        // Everything is valid: commit. The card leaves the hand and is paid for; its target is
        // remembered and not checked again (Advanced rulebook, Player Action Sequences).
        StartSequence();
        var sequenceStart = _sequenceStart;
        card.KeywordsWhenPlayed = GetCardKeywords(card);
        card.WasRightmostWhenPlayed = player.Hand[^1] == card;
        if (definition.Type == CardType.Spell) PrepareSpell(card);
        card.DestroyMinionAtTurnEnd = definition.Type == CardType.Minion
            && (definition.Deathrattle.Count > 0 || card.ExtraDeathrattles.Any(e => e.Count > 0))
            && player.Board.Any(m => !m.IsSilenced && !m.IsDormant && m.Definition.DiscountsDeathrattlesWithDoom);
        var cost = GetCost(card);
        if (TakeHealthCost(card) is { } paysWithHealth)
            DealDamage(player.Hero, player.Hero, cost);
        else
        {
            player.Mana -= cost;
            if (definition.Type == CardType.Spell)
                player.ManaSpentOnSpells += cost;
        }
        ConsumeCostEffects(card);
        player.Hand.Remove(card);
        card.CastOn = target;
        Raise(new CardPlayed(player.Index, card.Id, definition.Id, target?.Id)
        {
            CreatedBy = card.CreatedBy,
            Text = Cards.TryGet(definition.Id, out var printed) && printed.Text != definition.Text ? definition.Text : null,
        });

        // A minion enters play right away, so "whenever you play a card" summons can't take its spot;
        // its aura works from now on. Other cards enter play too (for the order of play).
        Minion? placed = null;
        Minion? magneticPlayed = null;
        if (magnetizeTarget is not null)
        {
            card.Order = NextOrder();
            // Magnetic is a minion play without a summon. Its play listeners see the hand
            // stats, while effects that require the played minion in play cannot target it.
            magneticPlayed = Register(new Minion(card.Id, player, definition, card.Order)
            {
                IsMagneticPlay = true,
                BuffAttack = card.BuffAttack,
                BuffHealth = card.BuffHealth,
                Keywords = card.KeywordsWhenPlayed!.Value,
                SummonStats = (definition.Attack + card.BuffAttack, definition.Health + card.BuffHealth),
            });
            Magnetize(card, magnetizeTarget);
        }
        else if (definition.Type == CardType.Minion)
            placed = SummonFromCard(card, Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count), fireSummoned: false);
        else
            card.Order = NextOrder();

        // On Play phase: "whenever you play a card / cast a spell" triggers, in one queue (Counterspell
        // too). Then the Overload, unless the spell was countered.
        var isSpell = definition.Type == CardType.Spell;
        Step(() =>
        {
            ReflectPlay(card);
            if (isSpell)
                CurrentSpellTarget = target; // Spellbender can change it meanwhile.
            if (isSpell)
                FireTogether((TriggerEvent.CardPlayed, card, null), (TriggerEvent.SpellCast, card, null));
            else
                Fire(TriggerEvent.CardPlayed, card);
        });
        if (isSpell)
        {
            target = CurrentSpellTarget;
            CurrentSpellTarget = null;
            card.CastOn = target;
        }

        if (!card.IsCountered)
        {
            player.Overload += definition.Overload;
            player.OverloadedThisGame += definition.Overload;
        }

        EndOfPhase();

        // Murmuring Elemental: the next Battlecry this turn happens twice.
        // Combo effects are part of OnPlay. Choose One uses the same pipeline but is not a Battlecry.
        var battlecries = definition.Type == CardType.Minion && definition.ChooseOne.Count == 0
            && HasFlag(player, PlayerFlag.DoubleMinionBattlecriesAndCombos) ? 2 : 1;
        if (!magnetize && !isSpell && played.OnPlay.Count > 0 && player.DoubleBattlecryTurn == Turn)
        {
            battlecries = 2;
            player.DoubleBattlecryTurn = null;
        }

        switch (definition.Type)
        {
            case CardType.Minion:
            {
                // The attachment was played, but never summoned as a separate minion.
                if (magnetizeTarget != null)
                {
                    Step(() => FireAfterTogether((TriggerEvent.MinionPlayed, magneticPlayed!), (TriggerEvent.AfterPlay, card)));
                    break;
                }

                // Battlecry phase. It happens even if the minion already left play (Rule 6 exception).
                Step(() =>
                {
                    for (var i = 0; i < battlecries; i++)
                        RunEffects(played.OnPlay, new EffectContext(this, player, LastSummonedFrom(placed!), target));
                });
                EndOfPhase();

                // After Play, then After Summon: only while the minion is in play and still yours
                // (a battlecry may have transformed it: Druid of the Claw; then it's the new one).
                var summoned = LastSummonedFrom(placed!);
                if (summoned != placed)
                    SeenAsSummoned(placed!, summoned, choseForm: definition.ChooseOne.Count > 0);
                bool StillHere() => LastSummonedFrom(placed!) == summoned && IsInPlay(summoned) && summoned.Controller == player;
                if (StillHere())
                {
                    Step(() => FireAfterTogether((TriggerEvent.MinionPlayed, summoned), (TriggerEvent.AfterPlay, card)));
                    // Potion of Polymorph turned it into a Sheep: you didn't summon the Sheep.
                    if (StillHere())
                        Step(() => FireAfter(TriggerEvent.MinionSummoned, summoned));
                }
                else
                    Step(() => FireAfter(TriggerEvent.AfterPlay, card));

                break;
            }
            case CardType.Weapon:
            {
                // Equipping phase: the new weapon's Battlecry while the old one is still equipped,
                // then it's equipped ("when you equip"), then the old weapon is destroyed.
                var weapon = CreateWeapon(card);
                Step(() =>
                {
                    for (var i = 0; i < battlecries; i++)
                        RunEffects(played.OnPlay, new EffectContext(this, player, weapon, target));
                    Equip(weapon);
                });
                EndOfPhase();
                break;
            }
            case CardType.Hero:
            {
                // Battlecry phase: the hero is replaced, then the Battlecry, then the Hero Power.
                Step(() =>
                {
                    ReplaceHero(player, definition, setHealth: false, replaceHeroPower: false);
                    for (var i = 0; i < battlecries; i++)
                        RunEffects(played.OnPlay, new EffectContext(this, player, player.Hero, target));
                    player.CyclingHeroPowers = definition.RotatingHeroPowers;
                    if (player.CyclingHeroPowers.Count > 0)
                        ReplaceHeroPower(player, Cards.Get(Rng.Pick(player.CyclingHeroPowers)));
                    else if (definition.HeroPowerId is { } heroPowerId && Cards.TryGet(heroPowerId, out var heroPower))
                        ReplaceHeroPower(player, heroPower);
                });
                EndOfPhase();
                break;
            }
            case CardType.Spell:
            {
                var neighbours = target is Minion && HasFlag(player, PlayerFlag.SpellsHitAdjacent)
                    ? Selectors.Resolve(Selector.AdjacentToTarget, new EffectContext(this, player, card, target)).ToArray()
                    : Array.Empty<Character>();
                // Spell Text phase; Counterspell stops only this and the Overload.
                if (!card.IsCountered)
                {
                    player.SpellsCastThisGame++;
                    player.SpellsCastThisTurn++;
                    player.SpellsCast.Add(definition);

                    // Spell Text phase: first Spellbender and the like change the target, then the text.
                    Step(() =>
                    {
                        CurrentSpellTarget = target;
                        Step(() => Fire(TriggerEvent.SpellText, card));
                        target = CurrentSpellTarget;
                        CurrentSpellTarget = null;
                        card.CastOn = target;
                        RememberTargetedSpell(player, definition, target);

                        if (definition.HasKeyword(Keyword.Secret))
                        {
                            card.Order = NextOrder();
                            player.Secrets.Add(card);
                            player.SecretsPlayedThisGame++;
                            Raise(new SecretPlayed(player.Index, card.Id));
                        }
                        else if (definition.Quest is not null)
                        {
                            StartQuest(player, card);
                        }
                        else
                        {
                            RunEffects(played.OnPlay, new EffectContext(this, player, card, target));
                        }
                    });
                    EndOfPhase();
                }

                // After Spell phase: after the spell's deaths and Deathrattles. Until patch 11.2 it
                // runs for a countered spell too (V1).
                Step(() =>
                {
                    if (!card.IsCountered || Rules.AfterSpellTriggersOnCounteredSpell)
                        FireAfterTogether((TriggerEvent.AfterSpellCast, card), (TriggerEvent.AfterPlay, card));
                    else
                        FireAfter(TriggerEvent.AfterPlay, card);
                });
                RepeatSpell(card, played, target);
                if (!card.IsCountered)
                {
                    foreach (var neighbour in neighbours)
                    {
                        if (!IsInPlay(neighbour) || neighbour.IsMortallyWounded || neighbour is Minion { IsDormant: true }) continue;
                        CastSpell(player, played with { ChooseOne = Array.Empty<string>() }, null, neighbour,
                            retainTarget: true, randomChoices: false);
                        EndOfPhase();
                    }
                }
                break;
            }
            default:
                throw new InvalidOperationException($"Can't play a card of type {definition.Type}.");
        }

        if (definition.Type is CardType.Weapon or CardType.Hero)
            Step(() => FireAfter(TriggerEvent.AfterPlay, card));

        // Added after the card resolves, so "Combo" means "you played another card before this one".
        player.CardsPlayedThisTurn.Add(definition);
        player.CardsPlayedThisGame.Add(definition);

        Settle();
        // Echo resolves after the play and its deaths. A countered spell does not
        // repeat, nor does a spell merely cast by another effect. Echo copies are
        // fresh printed cards, not copies of hand buffs or one-card cost changes.
        // In the modelled 2018 rules their cost may reach zero (no 16.0 floor).
        if (Phase == GamePhase.Playing)
            Step(() => FireAfter(TriggerEvent.AfterCardPlayed, card, sequenceStart));

        var innateEcho = (definition.Keywords | card.ExtraKeywords).HasFlag(Keyword.Echo);
        // Before patch 12.2, Glinda did not correctly echo Choose One minions that transformed.
        var auraEcho = card.KeywordsWhenPlayed!.Value.HasFlag(Keyword.Echo) && EchoAuraSources(player).Any()
            && (definition.ChooseOne.Count == 0 || placed is null || LastSummonedFrom(placed) == placed);
        if (Phase == GamePhase.Playing && !card.IsCountered && (innateEcho || auraEcho))
        {
            var original = Cards.TryGet(definition.Id, out var printedCard) ? printedCard : definition;
            if (AddToHand(player, original, createdBy: definition.Id) is { } echo)
                echo.ExpiresAtTurnEnd = true;
        }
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
            if (defender.IsImmune)
                return ActionResult.Fail("That character is Immune.");

            return defender.Controller.Board.Any(m => m.HasTaunt && !m.HasStealth && !m.IsMortallyWounded)
                ? ActionResult.Fail("A minion with Taunt is in the way.")
                : ActionResult.Fail("Invalid attack target.");
        }

        StartSequence();
        attacker.AttacksThisTurn++;
        if (attacker is { HasStealth: true } sneaky)
            RemoveStealth(sneaky);
        Raise(new AttackDeclared(attacker.Id, defender.Id));

        // Combat Preparation phase (Advanced rulebook, Combat): Proposed Attack events until the
        // defender stops changing (Explosive Trap, Freezing Trap; Noble Sacrifice and Misdirection
        // change it, which makes a new one), then the Attack event with the final defender
        // (Truesilver Champion). So every Proposed Attack trigger comes before every Attack trigger.
        CurrentAttack = (attacker, defender);
        Step(() =>
        {
            for (var i = 0; i < MaxRedirects; i++)
            {
                var proposed = CurrentAttack.Value.Defender;
                Step(() => FireTogether(
                    (TriggerEvent.ProposedAttack, attacker, proposed),
                    (TriggerEvent.ProposedAttacked, proposed, attacker)));
                if (CurrentAttack.Value.Defender == proposed)
                    break;
            }

            var final = CurrentAttack.Value.Defender;
            Step(() => FireTogether(
                (TriggerEvent.Attack, attacker, final),
                (TriggerEvent.Attacked, final, attacker)));
        });
        defender = CurrentAttack.Value.Defender;
        CurrentAttack = null;

        // Deaths from the preparation are processed, and the game can end here, before combat.
        // Combat happens only if both are still in play. A cancelled attack isn't used up, unless it
        // took two or more death phases to cancel (a Hearthstone bug, reproduced: rules.md E16).
        var deathPhases = EndOfPhase();
        CheckGameOver();
        if (Phase != GamePhase.Playing)
            return ActionResult.Ok();
        if (!IsInPlay(attacker) || !IsInPlay(defender))
        {
            if (deathPhases < 2 && IsInPlay(attacker))
                attacker.AttacksThisTurn--;
            Settle();
            return ActionResult.Ok();
        }

        // Combat damage is simultaneous: read both values before dealing any.
        // A defending hero deals no damage (weapons only count on your own turn).
        var damageToDefender = attacker.Attack;
        var damageToAttacker = defender is Hero ? 0 : defender.Attack;

        // Combat damage is one batch in the order it's dealt: the defender's "takes damage"
        // triggers resolve first (Advanced rulebook, Combat).
        Step(() =>
        {
            DealDamageCore(attacker, defender, damageToDefender, null, attacker is Hero ? attacker.Controller.Weapon : null);
            DealDamage(defender, attacker, damageToAttacker);

            if (attacker is Hero && attacker.Controller.Weapon is { } weapon)
            {
                // Before it can break: Frostmourne's last swing counts too.
                if (weapon.Definition.RemembersKills && defender is Minion { IsMortallyWounded: true } victim)
                    weapon.Remembered.Add(victim.Definition);
                LoseDurability(weapon, defender);
            }
        }, keepOrder: true);

        // "After this attacks a minion" (Knuckles) can still see who was attacked.
        CurrentAttack = (attacker, defender);
        Step(() => FireAfter(TriggerEvent.AfterAttack, attacker));
        CurrentAttack = null;

        Settle();
        return ActionResult.Ok();
    }

    /// <summary>How many times one attack's defender may change (Misdirection, Noble Sacrifice...).</summary>
    private const int MaxRedirects = 16;

    /// <summary>The attack being declared, while its "when attacked" effects resolve.</summary>
    internal (Character Attacker, Character Defender)? CurrentAttack { get; private set; }

    /// <summary>Changes the target of the attack being declared (Noble Sacrifice).</summary>
    internal void RedirectAttack(Character newDefender)
    {
        if (CurrentAttack is not { } attack || newDefender == attack.Attacker || !IsInPlay(newDefender))
            return;

        CurrentAttack = (attack.Attacker, newDefender);
        Raise(new AttackRedirected(attack.Attacker.Id, newDefender.Id));
    }

    /// <param name="option">For Choose One hero powers: index of the chosen option.</param>
    public ActionResult UseHeroPower(int? targetId = null, int? option = null)
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var player = CurrentPlayer;
        var heroPower = player.HeroPower;

        if (IsPassive(heroPower))
            return ActionResult.Fail("This Hero Power is passive.");
        if (HasFlag(player, PlayerFlag.HeroPowersDisabled))
            return ActionResult.Fail("Hero Powers are disabled.");
        if (player.HeroPowerUsedThisTurn)
            return ActionResult.Fail("You have already used your Hero Power this turn.");
        var cost = GetHeroPowerCost(player);
        if (cost > player.Mana)
            return ActionResult.Fail("Not enough mana.");
        if (NeedsBoardSpace(heroPower) && player.IsBoardFull)
            return ActionResult.Fail("Your board is full.");

        var optionCheck = ResolveOption(heroPower, ChoosesBoth(player) ? null : option, out var power, player);
        if (!optionCheck.Success)
            return optionCheck;

        var targetCheck = ResolveTarget(power, player, targetId, out var target);
        if (!targetCheck.Success)
            return targetCheck;
        target = RandomizeTarget(power, player, target);

        StartSequence();
        player.Mana -= cost;
        player.HeroPowerUsedThisTurn = true;
        var damageBonus = player.NextHeroPowerDamage;
        player.NextHeroPowerDamage = 0;
        player.NextHeroPowerFree = false;
        Raise(new HeroPowerUsed(player.Index, heroPower.Id, target?.Id));
        var context = new EffectContext(this, player, player.Hero, target)
            { IsHeroPower = true, HeroPowerDamageBonus = damageBonus };
        // Snapshot neighbours before the primary hit can remove or transform a minion.
        var targets = target is Minion && HasFlag(player, PlayerFlag.HeroPowerHitsAdjacent)
            ? Selectors.Resolve(Selector.TargetAndAdjacent, context).Cast<Character?>().ToArray()
            : new[] { target };
        foreach (var recipient in targets)
        {
            if (recipient is Minion m && (!IsInPlay(m) || m.IsDormant)) continue;
            RunEffects(power.OnPlay, context with { Target = recipient });
            if (recipient is not null && HasFlag(player, PlayerFlag.HeroPowerFreezes))
                Freeze(recipient);
        }

        Settle();
        return ActionResult.Ok();
    }

    /// <summary>The player gives up; the opponent wins. Can be done on either player's turn.</summary>
    public ActionResult Concede(int playerIndex)
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;
        if (playerIndex < 0 || playerIndex >= Players.Count)
            return ActionResult.Fail("No such player.");

        Phase = GamePhase.Over;
        Winner = Players[playerIndex].Opponent;
        Raise(new GameOver(Winner.Index));
        return ActionResult.Ok();
    }

    public ActionResult EndTurn()
    {
        if (!IsPlaying(out var notPlaying))
            return notPlaying;

        var player = CurrentPlayer;
        FinishTurn(player);
        if (Phase != GamePhase.Playing)
            return ActionResult.Ok();

        // Time Warp, Temporus: the same player goes again.
        if (player.ExtraTurns > 0)
        {
            player.ExtraTurns--;
            StartTurn(player);
        }
        else
        {
            StartTurn(player.Opponent);
        }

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
        if (GetCost(card) > player.Mana && FindHealthCost(card) is null)
            return ActionResult.Fail("Not enough mana.");
        if (definition.Quest is not null && player.Quest is not null)
            return ActionResult.Fail("You already have a Quest.");
        // A full board blocked Magnetic as well until patch 26.2.
        if ((definition.Type == CardType.Minion || NeedsBoardSpace(definition)) && player.IsBoardFull)
            return ActionResult.Fail("Your board is full.");
        if (definition.HasKeyword(Keyword.Secret))
        {
            if (player.Secrets.Any(s => s.Definition.Id == definition.Id))
                return ActionResult.Fail("You already have that Secret.");
            if (player.Secrets.Count >= Player.MaxSecrets)
                return ActionResult.Fail("You can't have more Secrets.");
        }

        if (definition.Unplayable)
            return ActionResult.Fail("This card can't be played.");

        if (definition.Requires is { } requires)
        {
            int Minions(Player p) => p.Board.Count(m => !m.IsDormant && !m.IsMortallyWounded);
            if (Minions(player.Opponent) < requires.EnemyMinions)
                return ActionResult.Fail(requires.EnemyMinions == 1 ? "There are no enemy minions." : "Not enough enemy minions.");
            if (Minions(player) + Minions(player.Opponent) < requires.Minions)
                return ActionResult.Fail("Not enough minions.");
            if (requires.Weapon && player.Weapon is null)
                return ActionResult.Fail("You need a weapon.");
        }

        // Targeted spells need a target to exist; battlecries just fizzle without one.
        if (definition.Type == CardType.Spell
            && definition.Target != TargetType.None
            && GetValidTargets(definition, player).Count == 0)
            return ActionResult.Fail("There are no valid targets.");

        return ActionResult.Ok();
    }

    /// <summary>
    /// For Choose One cards: the chosen option's target and effects in place of the card's own.
    /// </summary>
    private ActionResult ResolveOption(CardDefinition definition, int? option, out CardDefinition played, Player? player = null)
    {
        played = definition;
        if (definition.ChooseOne.Count == 0)
            return option is null ? ActionResult.Ok() : ActionResult.Fail("This card has no options to choose from.");

        // Fandral Staghelm: every option at once, with the first option's target that has one;
        // or the card's own combined effect ("chooseBoth": Druid of the Claw's combined form).
        if (option is null && player is not null && ChoosesBoth(player))
        {
            var options = GetOptions(definition);
            var targeted = options.FirstOrDefault(o => o.Target != TargetType.None);
            played = definition with
            {
                Target = targeted?.Target ?? TargetType.None,
                TargetFilter = targeted?.TargetFilter,
                TargetIf = targeted?.TargetIf,
                OnPlay = definition.ChooseBoth.Count > 0 ? definition.ChooseBoth : options.SelectMany(o => o.OnPlay).ToList(),
            };
            return ActionResult.Ok();
        }

        if (option is null)
            return ActionResult.Fail($"Choose one of the options (0-{definition.ChooseOne.Count - 1}).");
        if (option < 0 || option >= definition.ChooseOne.Count || !Cards.TryGet(definition.ChooseOne[option.Value], out var chosen))
            return ActionResult.Fail("There is no such option.");

        played = definition with
        {
            Target = chosen.Target,
            TargetFilter = chosen.TargetFilter,
            TargetIf = chosen.TargetIf,
            OnPlay = chosen.OnPlay,
        };
        return ActionResult.Ok();
    }

    /// <summary>A Hero Power that works by itself and can't be used (Valeera the Hollow's).</summary>
    /// <summary>
    /// Spells and Hero Powers that only summon minions for you (Reinforce, Totemic Call,
    /// Mirror Image) can't be used with a full board, like in Hearthstone.
    /// </summary>
    public static bool NeedsBoardSpace(CardDefinition card) =>
        card.Type is CardType.Spell or CardType.HeroPower
        && card.ChooseOne.Count == 0
        && card.OnPlay.Count > 0
        && card.OnPlay.All(e => e switch
        {
            SummonEffect s => s.Player == PlayerSelector.Friendly,
            SummonRandomEffect s => s.Player == PlayerSelector.Friendly,
            SummonJadeEffect s => s.Player == PlayerSelector.Friendly,
            SummonOneOfEffect => true,
            ScriptEffect { Name: "totemicCall" or "koboldHermit" } => true,
            _ => false,
        });

    public static bool IsPassive(CardDefinition heroPower) =>
        heroPower.OnPlay.Count == 0 && heroPower.ChooseOne.Count == 0 && heroPower.Target == TargetType.None;

    /// <summary>What the player's Hero Power costs right now (Raza the Chained changes it).</summary>
    public int GetHeroPowerCost(Player player) =>
        player.NextHeroPowerFree ? 0 : player.HeroPowerCost ?? player.CurrentHeroPowerCost ?? player.HeroPower.Cost;

    /// <summary>Mayor Noggenfogger: a chosen target is replaced by a random valid one.</summary>
    private Character? RandomizeTarget(CardDefinition played, Player player, Character? target)
    {
        if (target is null || !HasFlag(player, PlayerFlag.RandomTargets))
            return target;

        var targets = GetValidTargets(played, player);
        return targets.Count > 0 ? Rng.Pick(targets) : target;
    }

    /// <summary>"Costs Health instead of Mana" that applies to this card, if any (Cho'gall).</summary>
    private (Cards.Effects.Filter? Where, int Turn)? FindHealthCost(Card card)
    {
        foreach (var entry in card.Owner.CostsHealth)
        {
            if (entry.Turn == Turn && (entry.Where is null || entry.Where.Matches(card.Definition)))
                return entry;
        }

        return null;
    }

    private (Cards.Effects.Filter? Where, int Turn)? TakeHealthCost(Card card)
    {
        var entry = FindHealthCost(card);
        if (entry is { } found)
            card.Owner.CostsHealth.Remove(found);
        return entry;
    }

    /// <summary>
    /// What the player would pick from when playing this card from hand (with the given Choose One
    /// option): whether it takes a target right now and which characters are valid.
    /// For the UI; the actual check happens in <see cref="PlayCard"/>.
    /// </summary>
    public Targeting GetPlayTargeting(int cardId, int? option = null)
    {
        var card = CurrentPlayer.Hand.FirstOrDefault(c => c.Id == cardId);
        if (card is null || Phase != GamePhase.Playing)
            return Targeting.None;
        return GetTargeting(card.Definition, CurrentPlayer, option, card);
    }

    /// <summary>Like <see cref="GetPlayTargeting"/>, for the current player's hero power.</summary>
    public Targeting GetHeroPowerTargeting(int? option = null) =>
        Phase == GamePhase.Playing ? GetTargeting(CurrentPlayer.HeroPower, CurrentPlayer, option) : Targeting.None;

    private Targeting GetTargeting(CardDefinition definition, Player controller, int? option, Entity? source = null)
    {
        if (ChoosesBoth(controller))
            option = null;
        else if (definition.ChooseOne.Count > 0 && option is null)
            return Targeting.None;
        if (!ResolveOption(definition, option, out var played, controller).Success)
            return Targeting.None;

        var takesTarget = played.Target != TargetType.None
            && (played.TargetIf is null
                || played.TargetIf.IsMet(new EffectContext(this, controller, source ?? controller.Hero, Target: null)));
        if (!takesTarget)
            return Targeting.None;

        var targets = GetValidTargets(played, controller);
        // Battlecries with nothing to hit are simply skipped; spells and hero powers need a target.
        var required = played.Type is CardType.Spell or CardType.HeroPower;
        return new Targeting(true, required, targets.Select(t => t.Id).ToList());
    }

    /// <summary>The option cards of a Choose One card (empty for other cards).</summary>
    public IReadOnlyList<CardDefinition> GetOptions(CardDefinition definition) =>
        definition.ChooseOne.Select(id => Cards.TryGet(id, out var option) ? option : null)
            .OfType<CardDefinition>().ToList();

    private ActionResult ResolveTarget(CardDefinition definition, Player controller, int? targetId, out Character? target, Entity? source = null)
    {
        target = null;

        var takesTarget = definition.Target != TargetType.None
            && (definition.TargetIf is null
                || definition.TargetIf.IsMet(new EffectContext(this, controller, source ?? controller.Hero, Target: null)));
        if (!takesTarget)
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

        return GetEntity<Character>(targetId.Value) switch
        {
            Minion { HasStealth: true } stealthed when stealthed.Controller != controller =>
                ActionResult.Fail("You can't target a minion with Stealth."),
            { IsImmune: true } immune when immune.Controller != controller => ActionResult.Fail("That character is Immune."),
            _ => ActionResult.Fail("Invalid target."),
        };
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

    internal static bool IsInPlay(Character character) => character switch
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

/// <summary>Whether playing a card (or using a hero power) asks for a target, and which ones are valid.</summary>
/// <param name="TakesTarget">The player picks a target.</param>
/// <param name="Required">Without a valid target it can't be played at all (spells, hero powers).</param>
/// <param name="Targets">Ids of the valid targets.</param>
public sealed record Targeting(bool TakesTarget, bool Required, IReadOnlyList<int> Targets)
{
    public static readonly Targeting None = new(false, false, Array.Empty<int>());

    /// <summary>Can be played with these targets: either a target exists or none is needed.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsPossible => !TakesTarget || !Required || Targets.Count > 0;
}

