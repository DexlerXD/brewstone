using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Triggers, deathrattles, auras and the death phase.
///
/// Triggers and deathrattles don't run immediately: they are queued and resolved
/// in order once the current step is finished (like Hearthstone's queue).
/// After every player action the game "settles": it resolves the queue,
/// removes dead minions (queueing their deathrattles), and repeats until stable.
/// </summary>
public sealed partial class Game
{
    private const int MaxChainLength = 10_000;

    private readonly Queue<PendingEffect> _pending = new();

    private sealed record PendingEffect(
        string Kind,
        Entity Source,
        Player Controller,
        IReadOnlyList<EffectSpec> Effects,
        Entity? Subject,
        int? Position)
    {
        /// <summary>How much damage or healing the event was about.</summary>
        public int? Amount { get; init; }

        /// <summary>The event a trigger reacted to (null for deathrattles and the like).</summary>
        public TriggerEvent? Event { get; init; }
    }

    /// <summary>A trigger that answers an event, with what decides its place in the queue.</summary>
    /// <param name="Controller">Whose trigger it is: the dominant player's go first.</param>
    /// <param name="Zone">Where it is: in play (0), in the deck (1), in the hand (2).</param>
    /// <param name="Order">Its place in the order of play (in the deck or hand: its place there).</param>
    private readonly record struct Listener(PendingEffect Effect, Player Controller, int Zone, long Order);

    private const int InPlay = 0, InDeck = 1, InHand = 2;

    /// <summary>
    /// The queue order for triggers answering one event (Advanced rulebook, Rules 2a and DP1): first
    /// all of the dominant player's triggers, then the other player's; for each player those in play
    /// before those in the deck and hand; then the order of play, oldest first.
    /// </summary>
    private IEnumerable<PendingEffect> InQueueOrder(IEnumerable<Listener> listeners) =>
        listeners
            .OrderBy(l => l.Controller == DominantPlayer ? 0 : 1)
            .ThenBy(l => l.Zone)
            .ThenBy(l => l.Order)
            .Select(l => l.Effect);

    /// <summary>Queues every trigger that listens to this event, in queue order.</summary>
    /// <param name="cause">What caused the event (the damage source), for triggers with "by".</param>
    /// <param name="amount">Damage dealt, health restored, armor gained ("deal that much damage").</param>
    internal void Fire(TriggerEvent triggerEvent, Entity subject, Entity? cause = null, int? amount = null)
    {
        foreach (var pending in InQueueOrder(Listeners(triggerEvent, subject, cause, amount)))
            _pending.Enqueue(pending);
    }

    /// <summary>Every trigger that listens to this event, in no particular order.</summary>
    private List<Listener> Listeners(TriggerEvent triggerEvent, Entity subject, Entity? cause, int? amount)
    {
        var subjectOwner = ControllerOf(subject);
        var causeOwner = ControllerOf(cause);
        var result = new List<Listener>();

        bool Listens(TriggerSpec trigger, Entity owner, Player ownerPlayer) =>
            trigger.Event == triggerEvent
            && Matches(trigger.Scope, owner, ownerPlayer, subject, subjectOwner)
            && SubjectMatches(trigger.Where, subject)
            && (trigger.By is not { } by || (causeOwner is not null && by switch
            {
                PlayerSelector.Friendly => causeOwner == ownerPlayer,
                PlayerSelector.Enemy => causeOwner != ownerPlayer,
                _ => true,
            }))
            && (!trigger.ByThis || IsSameSource(cause, owner))
            && (!trigger.ByCard || cause is Card or Minion or Weapon)
            && (trigger.CauseWhere is null || (cause is not null && SubjectMatches(trigger.CauseWhere, cause)))
            && (trigger.If is null || trigger.If.IsMet(new EffectContext(this, ownerPlayer, owner, Target: null)
            {
                EventSubject = subject,
                EventAmount = amount,
            }));

        void Add(string kind, Entity source, Player controller, TriggerSpec trigger, int zone, long order, int times = 1)
        {
            if (trigger.Effects.Count == 0)
                return;
            for (var i = 0; i < times; i++)
            {
                var pending = new PendingEffect(kind, source, controller, trigger.Effects, subject, null)
                {
                    Amount = amount,
                    Event = trigger.Event,
                };
                result.Add(new Listener(pending, controller, zone, order));
            }
        }

        foreach (var minion in AllMinions.ToList())
        {
            // Drakkari Enchanter: end of turn effects twice.
            var times = triggerEvent == TriggerEvent.TurnEnd && HasFlag(minion.Controller, PlayerFlag.EndOfTurnTwice) ? 2 : 1;
            foreach (var trigger in minion.Triggers)
            {
                if (Listens(trigger, minion, minion.Controller))
                    Add("trigger", minion, minion.Controller, trigger, InPlay, minion.Order, times);
            }

            if (minion.IsSilenced)
                continue;
            // Given triggers work for whoever gave them and have their own place in the order of play.
            foreach (var (trigger, owner, order) in minion.ExtraTriggers)
            {
                if (Listens(trigger, minion, owner))
                    Add("trigger", minion, owner, trigger, InPlay, order);
            }
        }

        foreach (var player in Players)
        {
            if (player.Weapon is { } weapon)
            {
                foreach (var trigger in weapon.Definition.Triggers)
                {
                    if (Listens(trigger, weapon, player))
                        Add("trigger", weapon, player, trigger, InPlay, weapon.Order);
                }
            }

            foreach (var trigger in player.HeroPower.Triggers)
            {
                if (Listens(trigger, player.Hero, player))
                    Add("trigger", player.Hero, player, trigger, InPlay, player.HeroPowerOrder);
            }

            // "This turn, whenever..." (Stampede).
            foreach (var (trigger, order) in player.TurnTriggers.ToList())
            {
                if (Listens(trigger, player.Hero, player))
                    Add("trigger", player.Hero, player, trigger, InPlay, order);
            }

            // Quests listen on both players' turns.
            if (player.Quest is { } quest)
            {
                foreach (var trigger in quest.Definition.Triggers)
                {
                    if (Listens(trigger, quest, player))
                        Add("quest", quest, player, trigger, InPlay, quest.Order);
                }
            }

            // Secrets only work during the opponent's turn. FatalDamage is handled by DealDamage.
            if (player != CurrentPlayer)
            {
                foreach (var secret in player.Secrets.ToList())
                {
                    foreach (var trigger in secret.Definition.Triggers)
                    {
                        if (trigger.Event != TriggerEvent.FatalDamage && Listens(trigger, secret, player))
                            Add("secret", secret, player, trigger, InPlay, secret.Order);
                    }
                }
            }

            // Cards in the deck and hand: after the player's triggers in play, in their place in the zone.
            // (The rulebook has hand before deck; that order is unconfirmed after patch 9.2, so the
            // engine keeps deck before hand, as before.)
            var deck = player.Deck.ToList();
            for (var i = 0; i < deck.Count; i++)
            {
                foreach (var trigger in deck[i].Definition.DeckTriggers)
                {
                    if (Listens(trigger, deck[i], player))
                        Add("deckTrigger", deck[i], player, trigger, InDeck, i);
                }
            }

            var hand = player.Hand.ToList();
            for (var i = 0; i < hand.Count; i++)
            {
                foreach (var trigger in hand[i].Definition.HandTriggers)
                {
                    if (Listens(trigger, hand[i], player))
                        Add("handTrigger", hand[i], player, trigger, InHand, i);
                }
            }
        }

        return result;
    }

    /// <summary>"This minion deals damage": the cause is the owner (for a weapon: its hero).</summary>
    private static bool IsSameSource(Entity? cause, Entity owner) =>
        cause is not null && (cause == owner || (owner is Weapon weapon && cause == weapon.Owner.Hero));

    private static bool SubjectMatches(Filter? filter, Entity subject) => filter is null || subject switch
    {
        Character character => filter.Matches(character),
        Card card => filter.Matches(card.Definition),
        _ => false,
    };

    private static bool Matches(TriggerScope scope, Entity owner, Player ownerPlayer, Entity subject, Player? subjectPlayer)
    {
        return scope switch
        {
            TriggerScope.Self => subject == owner,
            TriggerScope.Friendly => subjectPlayer == ownerPlayer,
            TriggerScope.OtherFriendly => subjectPlayer == ownerPlayer && subject != owner,
            TriggerScope.Enemy => subjectPlayer is not null && subjectPlayer != ownerPlayer,
            TriggerScope.Any => true,
            TriggerScope.OtherAny => subject != owner,
            TriggerScope.FriendlyMinion => subject is Minion && subjectPlayer == ownerPlayer,
            TriggerScope.OtherFriendlyMinion => subject is Minion && subjectPlayer == ownerPlayer && subject != owner,
            TriggerScope.EnemyMinion => subject is Minion && subjectPlayer is not null && subjectPlayer != ownerPlayer,
            TriggerScope.AnyMinion => subject is Minion,
            TriggerScope.FriendlyHero => subject is Hero && subjectPlayer == ownerPlayer,
            _ => false,
        };
    }

    private void Enqueue(string kind, Entity source, Player controller, IReadOnlyList<EffectSpec> effects,
        Entity? subject, int? position, int? amount = null)
    {
        if (effects.Count > 0)
            _pending.Enqueue(new PendingEffect(kind, source, controller, effects, subject, position) { Amount = amount });
    }

    /// <summary>Runs queued triggers and deathrattles (and whatever they queue) in order.</summary>
    private void ResolvePending()
    {
        var steps = 0;
        while (_pending.Count > 0 && Phase == GamePhase.Playing)
        {
            if (++steps > MaxChainLength)
                throw new InvalidOperationException("Too many chained effects; is there an infinite loop?");

            var pending = _pending.Dequeue();

            // A minion or weapon that left play in the middle of the phase (returned to hand,
            // transformed) takes its queued triggers with it. Deathrattles still resolve
            // (Advanced rulebook, "Mid-Phase removal and triggers").
            if (pending.Kind == "trigger" && pending.Source switch
                {
                    Minion minion => !IsInPlay(minion),
                    Weapon weapon => weapon.Owner.Weapon != weapon,
                    _ => false,
                })
                continue;

            if (pending.Kind == "secret")
            {
                // A Secret triggers only once, even if two events queued it.
                if (pending.Source is not Card secret || !pending.Controller.Secrets.Contains(secret))
                    continue;
                // A minion that's already dead or gone (Explosive Runes before Potion of Polymorph)
                // doesn't set off the next Secret; that one stays.
                if (pending.Event is TriggerEvent.MinionPlayed or TriggerEvent.MinionSummoned
                    && pending.Subject is Minion played && (played.IsMortallyWounded || !IsInPlay(played)))
                    continue;
                RevealSecret(secret);
            }

            Raise(new EffectTriggered(pending.Source.Id, pending.Kind));

            var context = new EffectContext(this, pending.Controller, pending.Source, Target: null)
            {
                EventSubject = pending.Subject,
                Position = pending.Position,
                EventAmount = pending.Amount,
            };
            RunEffects(pending.Effects, context);
        }
    }

    /// <summary>
    /// Resolves everything that's pending and removes the dead until nothing changes.
    /// Runs after every complete action.
    /// </summary>
    internal void Settle()
    {
        var rounds = 0;
        while (Phase == GamePhase.Playing)
        {
            if (++rounds > MaxChainLength)
                throw new InvalidOperationException("The game doesn't settle; is there an infinite loop?");

            ResolvePending();
            var someoneDied = ProcessDeaths();
            if (!someoneDied && _pending.Count == 0)
                break;
        }

        if (Phase != GamePhase.Playing)
            _pending.Clear();
    }

    /// <summary>
    /// Removes mortally wounded minions in play order, queues their deathrattles
    /// and checks for the end of the game. Returns true if anything died.
    /// </summary>
    private bool ProcessDeaths()
    {
        if (Phase != GamePhase.Playing)
            return false;

        var dead = AllMinions
            .Where(m => m.IsMortallyWounded)
            .OrderBy(m => m.Order)
            .ToList();

        // Remove everyone first, so a minion dying at the same time
        // (e.g. Cult Master) doesn't react to the others' deaths.
        var positions = new List<int>(dead.Count);
        MinionsDiedThisTurn += dead.Count;
        foreach (var minion in dead)
        {
            positions.Add(minion.Controller.Board.IndexOf(minion));
            minion.Controller.Board.Remove(minion);
            minion.Controller.Graveyard.Add(minion.Definition);
            Raise(new MinionDied(minion.Controller.Index, minion.Id, minion.Definition.Id));
        }

        // Deaths in the order of play; for each, its Deathrattles and the "when a minion dies"
        // triggers together in queue order: Deathrattles have no priority (Advanced rulebook, Rule 7).
        for (var i = 0; i < dead.Count; i++)
        {
            var minion = dead[i];
            var listeners = Listeners(TriggerEvent.MinionDied, minion, cause: null, amount: null);
            foreach (var (effects, order) in minion.DeathrattlesInOrder())
            {
                if (effects.Count > 0)
                    listeners.Add(new Listener(
                        new PendingEffect("deathrattle", minion, minion.Controller, effects, minion, positions[i]),
                        minion.Controller, InPlay, order));
            }

            foreach (var pending in InQueueOrder(listeners))
                _pending.Enqueue(pending);
        }

        if (dead.Count > 0)
            RefreshAuras();

        var firstDead = Players[0].Hero.IsMortallyWounded;
        var secondDead = Players[1].Hero.IsMortallyWounded;
        if (firstDead || secondDead)
        {
            Phase = GamePhase.Over;
            Winner = (firstDead, secondDead) switch
            {
                (true, true) => null,
                (true, false) => Players[1],
                _ => Players[0],
            };
            Raise(new GameOver(Winner?.Index));
            return true;
        }

        return dead.Count > 0;
    }

    /// <summary>
    /// Recalculates aura bonuses on every minion. When an aura's health bonus goes away,
    /// the minion keeps its current health if it still fits under the new maximum
    /// (damage is taken from aura health first), like in Hearthstone.
    /// </summary>
    /// <summary>Two Warleaders make one "+2 Attack" line with Count 2.</summary>
    private static void AddAuraEnchantment(List<Enchantment> list, Minion source, int attack, int health, Keyword keywords)
    {
        var added = new Enchantment { SourceCardId = source.Definition.Id, Attack = attack, Health = health, Keywords = keywords, FromAura = true };
        if (list.FirstOrDefault(added.IsSameAs) is { } same)
            same.Count++;
        else
            list.Add(added);
    }

    internal void RefreshAuras()
    {
        var bonuses = AllMinions.ToDictionary(m => m, _ => (Attack: 0, Health: 0, Keywords: Keyword.None));
        var sources = AllMinions.ToDictionary(m => m, _ => new List<Enchantment>());
        var weaponBonus = Players.ToDictionary(p => p, _ => 0);

        foreach (var source in AllMinions)
        {
            foreach (var aura in source.Auras)
            {
                var context = new EffectContext(this, source.Controller, source, Target: null);
                if (aura.While is { } condition && !condition.IsMet(context))
                    continue;

                var times = Count(aura.Per, aura.PerWhere, source.Controller, source);
                weaponBonus[source.Controller] += aura.WeaponAttack * times;
                if (aura.Attack == 0 && aura.Health == 0 && aura.Keywords == Keyword.None)
                    continue;

                foreach (var target in Selectors.Resolve(aura.To, context).OfType<Minion>())
                {
                    if (!bonuses.ContainsKey(target))
                        continue;
                    var (attack, health, keywords) = bonuses[target];
                    bonuses[target] = (attack + aura.Attack * times, health + aura.Health * times, keywords | aura.Keywords);
                    AddAuraEnchantment(sources[target], source, aura.Attack * times, aura.Health * times, aura.Keywords);
                }
            }
        }

        foreach (var (minion, (attack, health, keywords)) in bonuses)
        {
            minion.AuraAttack = attack;
            minion.AuraKeywords = keywords;
            minion.AuraEnchantments = sources[minion];
            if (health < minion.AuraHealth)
                minion.Damage = Math.Max(0, minion.Damage - (minion.AuraHealth - health));
            minion.AuraHealth = health;
        }

        // Weapons: their own conditional bonuses (Spirit Claws), attack from armor (Bladed Gauntlet)
        // and minions' auras for the weapon (Spiteful Smith).
        foreach (var player in Players)
        {
            if (player.Weapon is not { } weapon)
                continue;

            var bonus = weaponBonus[player];
            foreach (var aura in weapon.Definition.Auras)
            {
                var context = new EffectContext(this, player, weapon, Target: null);
                if (aura.While is null || aura.While.IsMet(context))
                    bonus += aura.Attack * Count(aura.Per, aura.PerWhere, player, weapon);
            }

            if (weapon.Definition.AttackFromArmor)
                bonus += player.Hero.Armor;

            var baseAttack = weapon.BaseAttack;
            weapon.AuraAttack = bonus;
            weapon.BaseAttack = baseAttack;
        }
    }
}
