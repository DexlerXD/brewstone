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

    /// <summary>Queues every trigger in play that listens to this event.</summary>
    /// <param name="cause">What caused the event (the damage source), for triggers with "by".</param>
    /// <param name="amount">Damage dealt, health restored, armor gained ("deal that much damage").</param>
    internal void Fire(TriggerEvent triggerEvent, Entity subject, Entity? cause = null, int? amount = null)
    {
        var subjectOwner = ControllerOf(subject);
        var causeOwner = ControllerOf(cause);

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

        void Queue(string kind, Entity source, Player controller, TriggerSpec trigger, int times = 1)
        {
            for (var i = 0; i < times; i++)
            {
                if (trigger.Effects.Count > 0)
                    _pending.Enqueue(new PendingEffect(kind, source, controller, trigger.Effects, subject, null)
                    {
                        Amount = amount,
                        Event = trigger.Event,
                    });
            }
        }

        foreach (var minion in AllMinions.OrderBy(m => m.PlayOrder).ToList())
        {
            // Drakkari Enchanter: end of turn effects twice.
            var times = triggerEvent == TriggerEvent.TurnEnd && HasFlag(minion.Controller, PlayerFlag.EndOfTurnTwice) ? 2 : 1;
            foreach (var trigger in minion.Triggers)
            {
                if (Listens(trigger, minion, minion.Controller))
                    Queue("trigger", minion, minion.Controller, trigger, times);
            }

            if (minion.IsSilenced)
                continue;
            foreach (var (trigger, owner) in minion.ExtraTriggers)
            {
                if (Listens(trigger, minion, owner))
                    Queue("trigger", minion, owner, trigger);
            }
        }

        foreach (var player in Players)
        {
            if (player.Weapon is not { } weapon)
                continue;

            foreach (var trigger in weapon.Definition.Triggers)
            {
                if (Listens(trigger, weapon, player))
                    Queue("trigger", weapon, player, trigger);
            }
        }

        foreach (var player in Players)
        {
            foreach (var trigger in player.HeroPower.Triggers)
            {
                if (Listens(trigger, player.Hero, player))
                    Queue("trigger", player.Hero, player, trigger);
            }

            // "This turn, whenever..." (Stampede).
            foreach (var trigger in player.TurnTriggers.ToList())
            {
                if (Listens(trigger, player.Hero, player))
                    Queue("trigger", player.Hero, player, trigger);
            }

            // Quests listen on both players' turns.
            if (player.Quest is { } quest)
            {
                foreach (var trigger in quest.Definition.Triggers)
                {
                    if (Listens(trigger, quest, player))
                        Queue("quest", quest, player, trigger);
                }
            }
        }

        // Secrets only work during the opponent's turn. FatalDamage is handled by DealDamage.
        foreach (var player in Players.Where(p => p != CurrentPlayer))
        {
            foreach (var secret in player.Secrets.ToList())
            {
                foreach (var trigger in secret.Definition.Triggers)
                {
                    if (trigger.Event != TriggerEvent.FatalDamage && Listens(trigger, secret, player))
                        Queue("secret", secret, player, trigger);
                }
            }
        }

        foreach (var player in Players)
        {
            foreach (var card in player.Deck.Where(c => c.Definition.DeckTriggers.Count > 0).ToList())
            {
                foreach (var trigger in card.Definition.DeckTriggers)
                {
                    if (Listens(trigger, card, player))
                        Queue("deckTrigger", card, player, trigger);
                }
            }

            foreach (var card in player.Hand.Where(c => c.Definition.HandTriggers.Count > 0).ToList())
            {
                foreach (var trigger in card.Definition.HandTriggers)
                {
                    if (Listens(trigger, card, player))
                        Queue("handTrigger", card, player, trigger);
                }
            }
        }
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
            .OrderBy(m => m.PlayOrder)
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

        for (var i = 0; i < dead.Count; i++)
        {
            var minion = dead[i];
            Enqueue("deathrattle", minion, minion.Controller, minion.Deathrattle, minion, positions[i]);
            Fire(TriggerEvent.MinionDied, minion);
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
