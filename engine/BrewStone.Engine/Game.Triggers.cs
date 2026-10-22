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
        int? Position);

    /// <summary>Queues every trigger in play that listens to this event.</summary>
    /// <param name="cause">What caused the event (the damage source), for triggers with "by".</param>
    internal void Fire(TriggerEvent triggerEvent, Entity subject, Entity? cause = null)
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
            }));

        foreach (var minion in AllMinions.OrderBy(m => m.PlayOrder).ToList())
        {
            foreach (var trigger in minion.Triggers)
            {
                if (Listens(trigger, minion, minion.Controller))
                    Enqueue("trigger", minion, minion.Controller, trigger.Effects, subject, position: null);
            }
        }

        foreach (var player in Players)
        {
            if (player.Weapon is not { } weapon)
                continue;

            foreach (var trigger in weapon.Definition.Triggers)
            {
                if (Listens(trigger, weapon, player))
                    Enqueue("trigger", weapon, player, trigger.Effects, subject, position: null);
            }
        }

        foreach (var player in Players)
        {
            foreach (var trigger in player.HeroPower.Triggers)
            {
                if (Listens(trigger, player.Hero, player))
                    Enqueue("trigger", player.Hero, player, trigger.Effects, subject, position: null);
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
                        Enqueue("secret", secret, player, trigger.Effects, subject, position: null);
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
                        Enqueue("deckTrigger", card, player, trigger.Effects, subject, position: null);
                }
            }

            foreach (var card in player.Hand.Where(c => c.Definition.HandTriggers.Count > 0).ToList())
            {
                foreach (var trigger in card.Definition.HandTriggers)
                {
                    if (Listens(trigger, card, player))
                        Enqueue("handTrigger", card, player, trigger.Effects, subject, position: null);
                }
            }
        }
    }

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
        Entity? subject, int? position)
    {
        if (effects.Count > 0)
            _pending.Enqueue(new PendingEffect(kind, source, controller, effects, subject, position));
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
                RevealSecret(secret);
            }

            Raise(new EffectTriggered(pending.Source.Id, pending.Kind));

            var context = new EffectContext(this, pending.Controller, pending.Source, Target: null)
            {
                EventSubject = pending.Subject,
                Position = pending.Position,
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
    internal void RefreshAuras()
    {
        var bonuses = AllMinions.ToDictionary(m => m, _ => (Attack: 0, Health: 0, Keywords: Keyword.None));

        foreach (var source in AllMinions)
        {
            foreach (var aura in source.Auras)
            {
                var context = new EffectContext(this, source.Controller, source, Target: null);
                if (aura.While is { } condition && !condition.IsMet(context))
                    continue;

                foreach (var target in Selectors.Resolve(aura.To, context).OfType<Minion>())
                {
                    var (attack, health, keywords) = bonuses[target];
                    bonuses[target] = (attack + aura.Attack, health + aura.Health, keywords | aura.Keywords);
                }
            }
        }

        foreach (var (minion, (attack, health, keywords)) in bonuses)
        {
            minion.AuraAttack = attack;
            minion.AuraKeywords = keywords;
            if (health < minion.AuraHealth)
                minion.Damage = Math.Max(0, minion.Damage - (minion.AuraHealth - health));
            minion.AuraHealth = health;
        }
    }
}
