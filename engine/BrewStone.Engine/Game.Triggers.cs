using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Triggers, deathrattles, auras and the death phase, following the Advanced rulebook
/// (claude/rules.md in the project docs).
///
/// Events are collected in the current <see cref="EventFrame"/>: one step of an effect ("deal 1
/// damage to all minions"), one trigger resolving, or the player action itself. When the step
/// ends, its events resolve: simultaneous ones in the order of play of their subjects (Rule 2b),
/// each with its own queue of triggers, made when the event starts resolving (Rule 2c). A trigger
/// resolves completely, with everything it causes, before the next one starts (Rule 1:
/// depth-first). Deaths are only processed at the end of the action (or in a forced death phase),
/// and the game ends only when the action is over (Rule 9).
/// </summary>
public sealed partial class Game
{
    private const int MaxChainLength = 10_000;

    /// <summary>How deep triggers may nest (a trigger caused by a trigger caused by...).</summary>
    private const int MaxNesting = 250;

    /// <summary>Events waiting to resolve, innermost frame on top. The bottom one is the action itself.</summary>
    private readonly Stack<EventFrame> _frames = new(new[] { new EventFrame(keepOrder: false) });

    /// <summary>Triggers resolved in the current action, against infinite loops.</summary>
    private int _resolvedInAction;

    /// <summary>Events raised in one step, waiting to resolve.</summary>
    private sealed class EventFrame(bool keepOrder)
    {
        public List<FiredEvent> Events { get; } = new();

        /// <summary>Resolve in the order they happened (combat damage: the defender's first), not sorted.</summary>
        public bool KeepOrder { get; } = keepOrder;
    }

    /// <summary>
    /// An event waiting to resolve. <paramref name="Queue"/> makes its queue of triggers when the event
    /// starts resolving, so whoever entered play in the meantime can answer it (Rule 2c).
    /// </summary>
    /// <param name="Kind">The kind of event: simultaneous events of one kind resolve together.</param>
    /// <param name="SubjectOrder">The subject's place in the order of play.</param>
    private sealed record FiredEvent(string Kind, long SubjectOrder, Func<IEnumerable<PendingEffect>> Queue);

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

        /// <summary>The trigger, whose conditions are checked right before it resolves.</summary>
        public TriggerSpec? Trigger { get; init; }
        public bool RequiresSourceInPlay { get; init; }
    }

    /// <summary>A trigger that answers an event, with what decides its place in the queue.</summary>
    /// <param name="Controller">Whose trigger it is: the dominant player's go first.</param>
    /// <param name="Zone">Where it is: in play (0), in the deck (1), in the hand (2).</param>
    /// <param name="Order">Its place in the order of play (in the deck or hand: its place there).</param>
    /// <param name="Priority">An exception that moves it among its player's triggers (E1).</param>
    private readonly record struct Listener(
        PendingEffect Effect, Player Controller, int Zone, long Order, TriggerPriority Priority = TriggerPriority.Normal);

    private const int InPlay = 0, InDeck = 1, InHand = 2;

    /// <summary>
    /// The queue order for triggers answering one event (Advanced rulebook, Rules 2a and DP1): first
    /// all of the dominant player's triggers, then the other player's; for each player those with
    /// priority "last" after the rest (E1, Redemption); those in play before those in the deck and
    /// hand; then the order of play, oldest first.
    /// </summary>
    private IEnumerable<PendingEffect> InQueueOrder(IEnumerable<Listener> listeners) =>
        listeners
            .OrderBy(l => l.Controller == DominantPlayer ? 0 : 1)
            .ThenBy(l => l.Priority)
            .ThenBy(l => l.Zone)
            .ThenBy(l => l.Order)
            .Select(l => l.Effect);

    /// <summary>
    /// Minions that entered play since the last Summon Resolution Step; their "whenever you summon"
    /// triggers resolve there (Advanced rulebook, Summon Resolution Step).
    /// </summary>
    private readonly List<Minion> _summonEvents = new();

    /// <summary>
    /// The newest place in the order of play when the current player action started. "After"
    /// triggers of the action's own phases (After Play, After Summon, After Spell, after attack)
    /// only work for what was in play then (Advanced rulebook, patch 9.2).
    /// </summary>
    private long _sequenceStart = long.MaxValue;

    private HashSet<Card> _handAtSequenceStart = new();
    private void StartSequence()
    {
        _sequenceStart = _nextOrder;
        _handAtSequenceStart = Players.SelectMany(p => p.Hand).ToHashSet();
    }

    /// <summary>
    /// One event that several kinds of triggers answer in a single queue: playing a spell is both
    /// "whenever you play a card" and "whenever you cast a spell" (On Play phase); an attack is both
    /// "whenever this attacks" and "when your hero is attacked".
    /// </summary>
    private void FireTogether(params (TriggerEvent Event, Entity Subject, Entity? Cause)[] events)
    {
        _frames.Peek().Events.Add(new FiredEvent(string.Join("+", events.Select(e => e.Event)), events[0].Subject.Order,
            () => InQueueOrder(events.SelectMany(e => Listeners(e.Event, e.Subject, e.Cause, amount: null)))));
    }

    /// <summary>
    /// An "after" event of the player action itself: only triggers that were in play when the
    /// action started answer it (Wild Pyromancer summoned by the spell doesn't react to that spell).
    /// </summary>
    private void FireAfter(TriggerEvent triggerEvent, Entity subject, long? sequenceStart = null)
        => QueueAfter(sequenceStart ?? _sequenceStart, new[] { (triggerEvent, subject) });

    /// <summary>After Play shares one queue with the card type's "after" triggers.</summary>
    private void FireAfterTogether(params (TriggerEvent Event, Entity Subject)[] events) => QueueAfter(_sequenceStart, events);

    private void QueueAfter(long start, IReadOnlyList<(TriggerEvent Event, Entity Subject)> events)
    {
        var hand = _handAtSequenceStart;
        // AfterCardPlayed runs after Settle has reset the active sequence; retain its original cutoff.
        _frames.Peek().Events.Add(new FiredEvent(string.Join("+", events.Select(e => e.Event)), events[0].Subject.Order,
            () => InQueueOrder(events.SelectMany(e => Listeners(e.Event, e.Subject, cause: null, amount: null))
                .Where(l => (l.Zone != InPlay || l.Order <= start)
                    && (l.Zone != InHand || l.Effect.Source is Card card && hand.Contains(card))))));
    }

    /// <summary>
    /// Raises an event in the current step. Every trigger that listens to it resolves when the step
    /// ends, in queue order.
    /// </summary>
    /// <param name="cause">What caused the event (the damage source), for triggers with "by".</param>
    /// <param name="amount">Damage dealt, health restored, armor gained ("deal that much damage").</param>
    internal void Fire(TriggerEvent triggerEvent, Entity subject, Entity? cause = null, int? amount = null, Entity? overkill = null)
    {
        _frames.Peek().Events.Add(new FiredEvent(triggerEvent.ToString(), subject.Order,
            () => InQueueOrder(Listeners(triggerEvent, subject, cause, amount, overkill))));
    }

    /// <summary>Every trigger that listens to this event, in no particular order.</summary>
    private List<Listener> Listeners(TriggerEvent triggerEvent, Entity subject, Entity? cause, int? amount, Entity? overkill = null)
    {
        var subjectOwner = ControllerOf(subject);
        var causeOwner = ControllerOf(cause);
        var result = new List<Listener>();

        bool Listens(TriggerSpec trigger, Entity owner, Player ownerPlayer) =>
            // Overkill shares the damage event queue and its play-order sorting.
            (trigger.Event == triggerEvent || (trigger.Event == TriggerEvent.Overkill && overkill == owner))
            && Matches(trigger.Scope, owner, ownerPlayer, subject, subjectOwner)
            && SubjectMatches(trigger.Where, subject, triggerEvent)
            && (trigger.By is not { } by || (causeOwner is not null && by switch
            {
                PlayerSelector.Friendly => causeOwner == ownerPlayer,
                PlayerSelector.Enemy => causeOwner != ownerPlayer,
                _ => true,
            }))
            && (!trigger.ByThis || IsSameSource(cause, owner))
            && (!trigger.ByCard || cause is Card or Minion or Weapon)
            && (trigger.CauseWhere is null || (cause is not null && SubjectMatches(trigger.CauseWhere, cause)))
            // Only queuing conditions (E13) are checked now; trigger conditions wait for Resolve.
            && (trigger.QueueIf is null || trigger.QueueIf.IsMet(new EffectContext(this, ownerPlayer, owner, Target: null)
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
                    Trigger = trigger,
                };
                result.Add(new Listener(pending, controller, zone, order, trigger.Priority));
            }
        }

        // The spell is no longer in hand and never enters play. Only the card
        // responsible for this particular hit can contribute its Overkill effects.
        if (overkill is Card { Definition.Type: CardType.Spell } spell)
        {
            foreach (var trigger in spell.Definition.Triggers)
                if (trigger.Event == TriggerEvent.Overkill && Listens(trigger, spell, spell.Owner))
                    Add("trigger", spell, spell.Owner, trigger, InPlay, spell.Order);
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
                if (hand[i].CopiesLastMinionPlayed || hand[i].Definition.CopiesLastMinionPlayed)
                {
                    var copying = new TriggerSpec
                    {
                        Event = TriggerEvent.AfterPlay, Scope = TriggerScope.Friendly,
                        Where = new Filter { Type = CardType.Minion },
                        Effects = new[] { ScriptEffect.Runtime("copyLastMinionPlayed") },
                    };
                    if (Listens(copying, hand[i], player))
                        Add("handTrigger", hand[i], player, copying, InHand, i);
                }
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

    private bool SubjectMatches(Filter? filter, Entity subject, TriggerEvent? triggerEvent = null) => filter is null || subject switch
    {
        // Play and summon triggers see the stats the minion was summoned with (V15, V16).
        Minion { SummonStats: { } stats } minion
            when triggerEvent is TriggerEvent.MinionPlayed or TriggerEvent.MinionSummoned or TriggerEvent.Summoned
                 && (Rules.SummonTriggersSeeStatsBeforeAuras || minion.AlwaysSeenAsSummoned)
            => filter.Matches(minion, stats.Attack, stats.Health),
        Character character => filter.Matches(character),
        Card { KeywordsWhenPlayed: { } keywords } card when triggerEvent == TriggerEvent.CardPlayed
            => filter.Matches(card.Definition with { Keywords = keywords }),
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

    /// <summary>Adds an effect that runs by itself when the current step ends (a Deathrattle triggered on purpose, a discard effect).</summary>
    private void Enqueue(string kind, Entity source, Player controller, IReadOnlyList<EffectSpec> effects,
        Entity? subject, int? position, int? amount = null, bool requiresSourceInPlay = false)
    {
        if (effects.Count == 0)
            return;
        var pending = new PendingEffect(kind, source, controller, effects, subject, position)
            { Amount = amount, RequiresSourceInPlay = requiresSourceInPlay };
        _frames.Peek().Events.Add(new FiredEvent(kind, subject?.Order ?? 0, () => new[] { pending }));
    }

    /// <summary>
    /// Runs one step of an effect: events it raises resolve when it ends, before the next step
    /// (Blizzard: the Dragon Egg's Whelp appears before the freeze, and gets frozen).
    /// </summary>
    internal void Step(Action body, bool keepOrder = false)
    {
        if (_frames.Count > MaxNesting)
            throw new InvalidOperationException("Triggers nest too deep; is there an infinite loop?");

        var frame = new EventFrame(keepOrder);
        _frames.Push(frame);
        try
        {
            body();
            ResolveFrame(frame);
        }
        finally
        {
            _frames.Pop();
        }
    }

    /// <summary>Resolves the events raised so far in the current step (one missile of several).</summary>
    internal void ResolvePending() => ResolveFrame(_frames.Peek());

    private void ResolveFrame(EventFrame frame)
    {
        while (frame.Events.Count > 0 && Phase == GamePhase.Playing)
        {
            var events = frame.Events.ToList();
            frame.Events.Clear();
            if (!frame.KeepOrder)
                events = Simultaneous(events);

            foreach (var fired in events)
            {
                if (Phase != GamePhase.Playing)
                    return;
                // The queue is made when the event starts resolving and doesn't change after (Rule 2c).
                foreach (var pending in fired.Queue().ToList())
                    Resolve(pending);
            }
        }
    }

    /// <summary>
    /// Simultaneous events in resolution order (Rule 2b): events of the same kind together, in the order
    /// of play of their subjects; kinds in the order they first happened (all damage, then the healing
    /// from Lifesteal).
    /// </summary>
    private static List<FiredEvent> Simultaneous(List<FiredEvent> events)
    {
        var kindRank = new Dictionary<string, int>();
        foreach (var fired in events)
            kindRank.TryAdd(fired.Kind, kindRank.Count);

        return events
            .Select((fired, index) => (fired, index))
            .OrderBy(e => kindRank[e.fired.Kind])
            .ThenBy(e => e.fired.SubjectOrder)
            .ThenBy(e => e.index)
            .Select(e => e.fired)
            .ToList();
    }

    /// <summary>Resolves one trigger, Deathrattle or Secret completely, with everything it causes (Rule 1).</summary>
    private void Resolve(PendingEffect pending)
    {
        if (Phase != GamePhase.Playing)
            return;
        if (++_resolvedInAction > MaxChainLength)
            throw new InvalidOperationException("Too many chained effects; is there an infinite loop?");

        // A minion or weapon that left play in the middle of the phase (returned to hand,
        // transformed) takes its queued triggers with it. Deathrattles still resolve
        // (Advanced rulebook, "Mid-Phase removal and triggers").
        if ((pending.Kind == "trigger" || pending.RequiresSourceInPlay) && pending.Source switch
            {
                Minion minion => !IsInPlay(minion),
                Weapon weapon => weapon.Owner.Weapon != weapon,
                _ => false,
            })
            return;

        if (pending.Kind == "secret")
        {
            // A Secret triggers only once, even if two events queued it.
            if (pending.Source is not Card secret || !pending.Controller.Secrets.Contains(secret))
                return;
            // A minion that's already dead or gone (Explosive Runes before Potion of Polymorph)
            // doesn't set off the next Secret; that one stays.
            if (pending.Event is TriggerEvent.MinionPlayed or TriggerEvent.MinionSummoned
                && pending.Subject is Minion played && (played.IsMortallyWounded || !IsInPlay(played)))
                return;
        }

        var context = new EffectContext(this, pending.Controller, pending.Source, Target: null)
        {
            EventSubject = pending.Subject,
            Position = pending.Position,
            EventAmount = pending.Amount,
        };

        // Trigger conditions are checked right before the trigger resolves; a queuing condition
        // (E13) is checked again (Advanced rulebook, "Trigger conditions and Queuing conditions").
        // A Secret whose condition fails stays hidden.
        if (pending.Trigger is { } trigger
            && ((trigger.QueueIf is not null && !trigger.QueueIf.IsMet(context))
                || (trigger.If is not null && !trigger.If.IsMet(context))))
            return;

        Step(() =>
        {
            if (pending.Kind == "secret")
                RevealSecret((Card)pending.Source);

            Raise(new EffectTriggered(pending.Source.Id, pending.Kind));
            RunEffects(pending.Effects, context);
        });
    }

    /// <summary>
    /// The end of a player action (or of a step of the turn): ends the phase (<see cref="EndOfPhase"/>),
    /// then checks whether the game is over (Rule 9).
    /// </summary>
    internal void Settle()
    {
        if (_frames.Count == 1)
            _resolvedInAction = 0;

        EndOfPhase();
        CheckGameOver();
        if (_frames.Count == 1)
            _sequenceStart = long.MaxValue;
    }

    /// <summary>
    /// The end of an outermost phase: resolves what's pending, the Summon Resolution Step, then
    /// processes deaths; repeats until nothing happens (Rules 3, 4, 7, 8). The game doesn't end here:
    /// a sequence goes on to its next phase even if a hero died.
    /// </summary>
    /// <returns>How many death phases there were.</returns>
    private int EndOfPhase()
    {
        var rounds = 0;
        var deathPhases = 0;
        while (Phase == GamePhase.Playing)
        {
            if (++rounds > MaxChainLength)
                throw new InvalidOperationException("The game doesn't settle; is there an infinite loop?");

            // Rule 4a: an aura update (Attack/Health), the Summon Resolution Step and another
            // update, then the Death Creation Step, an aura update (other) and the death phase.
            ResolvePending();
            UpdateAuras();
            if (_summonEvents.Count > 0)
            {
                ResolveSummonEvents();
                UpdateAuras();
            }

            var someoneDied = ProcessDeaths();
            if (someoneDied)
                deathPhases++;
            if (!someoneDied && _frames.Peek().Events.Count == 0 && _summonEvents.Count == 0)
                break;
        }

        return deathPhases;
    }

    /// <summary>
    /// A death phase in the middle of an effect (Defile between casts, Yogg-Saron between spells):
    /// the dead are removed and their deaths resolve once; deaths this causes wait for the end of the
    /// action, and the game doesn't end here (Advanced rulebook, "Forced Death Phase").
    /// </summary>
    internal void ForcedDeathPhase()
    {
        // Here the aura update (Attack/Health) only comes after the Summon Resolution Step
        // (Advanced rulebook, "Unusual Aura Update timings").
        ResolvePending();
        ResolveSummonEvents();
        UpdateAuras();
        ProcessDeaths();
        // Since Kobolds & Catacombs (V9): an aura update, the Summon Resolution Step and the
        // other auras before the effect goes on.
        UpdateAuras();
        ResolveSummonEvents();
        UpdateOtherAuras();
    }

    /// <summary>
    /// The Summon Resolution Step: "whenever you summon" triggers for each minion that entered play
    /// since the last one, in the order of play, if it's still in play.
    /// </summary>
    private void ResolveSummonEvents()
    {
        while (_summonEvents.Count > 0 && Phase == GamePhase.Playing)
        {
            var summoned = _summonEvents.OrderBy(m => m.Order).ToList();
            _summonEvents.Clear();
            Step(() =>
            {
                foreach (var minion in summoned.Where(IsInPlay))
                    Fire(TriggerEvent.Summoned, minion);
            });
        }
    }

    /// <summary>
    /// The Death Creation Step and the death phase: removes everything mortally wounded at once,
    /// then resolves the deaths in the order of play, each with its Deathrattles and "when a minion
    /// dies" triggers in queue order (Rule 7). A hero that is mortally wounded here loses when the
    /// action ends, even if it's replaced later. Returns true if a minion died.
    /// </summary>
    private bool ProcessDeaths()
    {
        if (Phase != GamePhase.Playing)
            return false;

        foreach (var player in Players)
        {
            if (player.Hero.IsMortallyWounded)
                player.IsLosing = true;
        }

        // Minions and broken weapons die together, in the order of play (Advanced rulebook,
        // Combat: Death's Bite and the minion it killed).
        var dead = AllMinions
            .Where(m => m.IsMortallyWounded)
            .Cast<Entity>()
            .Concat(_replacedWeapons)
            .Concat(Players.Select(p => p.Weapon).Where(w => w is { IsBroken: true }).Cast<Entity>())
            .OrderBy(e => e.Order)
            .ToList();
        _replacedWeapons.Clear();
        if (dead.Count == 0)
        {
            UpdateOtherAuras();
            return false;
        }

        // Remove everyone first, so a minion dying at the same time
        // (e.g. Cult Master) doesn't react to the others' deaths.
        var positions = new List<int>(dead.Count);
        foreach (var entity in dead)
        {
            if (entity is Minion minion)
            {
                MinionsDiedThisTurn++;
                positions.Add(minion.Controller.Board.IndexOf(minion));
                minion.Controller.Board.Remove(minion);
                minion.Controller.Graveyard.Add(minion.Definition);
                if (minion.Definition.Race is Race.Mechanical or Race.All)
                    minion.Controller.MechDeaths.Add(new MechDeath(minion.Definition,
                        minion.MagneticUpgrades.Select(u => u.Copy()).ToArray()));
                Raise(new MinionDied(minion.Controller.Index, minion.Id, minion.Definition.Id));
            }
            else if (entity is Weapon weapon)
            {
                positions.Add(-1);
                if (weapon.Owner.Weapon == weapon)
                    weapon.Owner.Weapon = null;
                weapon.Owner.DestroyedWeapons.Add(weapon.Definition);
                Raise(new WeaponDestroyed(weapon.Owner.Index, weapon.Id, weapon.Definition.Id));
            }
        }

        // Only the other auras: Attack and Health from the dead stay until the next update
        // (Advanced rulebook, Rule 4a; Stormwind Champion and Redemption).
        UpdateOtherAuras();

        // Each death's queue is made when it starts resolving: a Secret put into play by an earlier
        // Deathrattle (Mad Scientist) can answer a later death.
        Step(() =>
        {
            for (var i = 0; i < dead.Count; i++)
            {
                if (dead[i] is Weapon weapon)
                {
                    _frames.Peek().Events.Add(new FiredEvent("death", weapon.Order, () =>
                    {
                        var listeners = Listeners(TriggerEvent.WeaponDestroyed, weapon, cause: null, amount: null);
                        for (var repeat = 0; repeat < (HasFlag(weapon.Owner, PlayerFlag.DoubleDeathrattles) ? 2 : 1); repeat++)
                        if (weapon.Definition.Deathrattle.Count > 0)
                            listeners.Add(new Listener(
                                new PendingEffect("deathrattle", weapon, weapon.Owner, weapon.Definition.Deathrattle, weapon, null),
                                weapon.Owner, InPlay, weapon.Order));
                        return InQueueOrder(listeners);
                    }));
                    continue;
                }

                var (minion, position) = ((Minion)dead[i], positions[i]);
                _frames.Peek().Events.Add(new FiredEvent("death", minion.Order, () =>
                {
                    var listeners = Listeners(TriggerEvent.MinionDied, minion, cause: null, amount: null);
                    foreach (var (effects, order) in minion.DeathrattlesInOrder())
                    {
                        for (var repeat = 0; repeat < (HasFlag(minion.Controller, PlayerFlag.DoubleDeathrattles) ? 2 : 1); repeat++)
                        if (effects.Count > 0)
                            listeners.Add(new Listener(
                                new PendingEffect("deathrattle", minion, minion.Controller, effects, minion, position),
                                minion.Controller, InPlay, order));
                    }

                    return InQueueOrder(listeners);
                }));
            }
        }, keepOrder: true);

        return true;
    }

    /// <summary>The game ends when an action is over and a hero died during it (both: a draw).</summary>
    private void CheckGameOver()
    {
        if (Phase == GamePhase.Playing)
        {
            var (first, second) = (Players[0].IsLosing, Players[1].IsLosing);
            if (!first && !second)
                return;

            Phase = GamePhase.Over;
            Winner = (first, second) switch
            {
                (true, true) => null,
                (true, false) => Players[1],
                _ => Players[0],
            };
            Raise(new GameOver(Winner?.Index));
        }

        foreach (var frame in _frames)
            frame.Events.Clear();
        _summonEvents.Clear();
    }

    /// <summary>Two Warleaders make one "+2 Attack" line with Count 2.</summary>
    private static void AddAuraEnchantment(List<Enchantment> list, Minion source, int attack, int health, Keyword keywords)
    {
        var added = new Enchantment { SourceCardId = source.Definition.Id, Attack = attack, Health = health, Keywords = keywords, FromAura = true };
        if (list.FirstOrDefault(added.IsSameAs) is { } same)
            same.Count++;
        else
            list.Add(added);
    }

    /// <summary>
    /// Both aura updates, as when a minion is summoned (Advanced rulebook, Rule 4b).
    /// </summary>
    internal void RefreshAuras()
    {
        UpdateAuras();
        UpdateOtherAuras();
    }

    /// <summary>
    /// The aura update (other): rules the player's minions give the player (Auchenai Soulpriest,
    /// Prophet Velen, Drakkari Enchanter, Violet Illusionist…). Between updates the player keeps
    /// them even if the minion has left play, and doesn't get them from a new one
    /// (Advanced rulebook, Rule 4c).
    /// </summary>
    private void UpdateOtherAuras()
    {
        foreach (var player in Players)
            Array.Clear(player.AuraFlags);
        foreach (var minion in AllMinions)
        {
            if (minion.IsSilenced || minion.IsDormant)
                continue;
            foreach (var flag in minion.Definition.PlayerAuras)
            {
                foreach (var player in IsGlobal(flag) ? Players : new[] { minion.Controller })
                    player.AuraFlags[(int)flag]++;
            }
        }
    }

    /// <summary>
    /// The aura update (Attack/Health): recalculates aura bonuses on every minion and weapon
    /// (Advanced rulebook, Rule 4a). Only done at the end of the outermost phase and when a
    /// minion is summoned, so a bonus stays while its source is gone in the middle of a phase,
    /// and Enrage starts and ends here. When an aura's health bonus goes away, the minion keeps
    /// its current health if it still fits under the new maximum (damage is taken from aura
    /// health first), like in Hearthstone.
    /// </summary>
    private void UpdateAuras()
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
