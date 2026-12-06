using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Rules that only a few cards use: player-wide auras, dormant minions, quests, C'Thun,
/// casting spells from effects, extra turns, cards that change in hand.
/// </summary>
public sealed partial class Game
{
    /// <summary>Minions that died this turn, on both sides (Wicked Skeleton).</summary>
    internal int MinionsDiedThisTurn { get; set; }

    /// <summary>The target of the spell being cast, while its "when a spell is cast" triggers resolve (Spellbender).</summary>
    internal Character? CurrentSpellTarget { get; set; }

    #region Player auras

    /// <summary>Flags that apply to everyone, whoever controls the minion.</summary>
    private static bool IsGlobal(PlayerFlag flag) => flag is PlayerFlag.HeroPowersDisabled or PlayerFlag.RandomTargets;

    /// <summary>How many active sources give the player this rule (Prophet Velen stacks).</summary>
    /// <remarks>
    /// Minions give these as of the last aura update (other); flags for this turn (Commanding
    /// Shout) work at once.
    /// </remarks>
    public int CountFlag(Player player, PlayerFlag flag) =>
        (player.TemporaryFlags.Contains(flag) ? 1 : 0) + player.AuraFlags[(int)flag];

    public bool HasFlag(Player player, PlayerFlag flag) => CountFlag(player, flag) > 0;

    /// <summary>Distinct Discover options; a class pool used a fourfold own-class weight before 15.2.</summary>
    internal List<CardDefinition> DiscoverOptions(IEnumerable<CardDefinition> pool, int count, CardClass? weightedClass = null)
    {
        var left = pool.Distinct().ToList(); var options = new List<CardDefinition>();
        while (options.Count < count && left.Count > 0)
        {
            var weighted = weightedClass is { } heroClass
                ? left.SelectMany(c => Enumerable.Repeat(c,
                    c.Class == heroClass || c.Classes.Contains(heroClass) ? Rules.DiscoverClassCardWeight : 1)).ToList()
                : left;
            var chosen = Rng.Pick(weighted); options.Add(chosen); left.Remove(chosen);
        }
        return options;
    }

    /// <summary>Prophet Velen: spells and the Hero Power deal and restore double (per Velen).</summary>
    internal int SpellMultiplier(EffectContext ctx) =>
        ctx.IsSpell || ctx.IsHeroPower
            ? 1 << Math.Min(7, CountFlag(ctx.Controller, PlayerFlag.DoubleSpellAndPower)
                + (ctx.IsHeroPower ? CountFlag(ctx.Controller, PlayerFlag.DoubleHeroPower) : 0))
            : 1;

    /// <summary>Whether "Choose One" cards of this player play every option (Fandral Staghelm).</summary>
    public bool ChoosesBoth(Player player) => HasFlag(player, PlayerFlag.ChooseBoth);

    #endregion

    #region Dormant minions

    public void SetDormant(Minion minion, bool dormant)
    {
        if (minion.IsDormant == dormant)
            return;

        minion.IsDormant = dormant;
        if (!dormant)
            minion.IsSummoningSick = true;
        Raise(new DormancyChanged(minion.Id, dormant));
        RefreshAuras();
    }

    #endregion

    #region Quests

    /// <summary>Puts a Quest into play (one at a time).</summary>
    private void StartQuest(Player player, Card quest)
    {
        quest.Order = NextOrder();
        player.Quest = quest;
        quest.Progress = 0;
        Raise(new QuestStarted(player.Index, quest.Id, quest.Definition.Id, quest.Definition.Quest!.Goal));
    }

    /// <summary>Moves the quest forward (or sets its progress); completes it at the goal.</summary>
    public void AdvanceQuest(Card quest, int amount, int? setTo = null)
    {
        var player = quest.Owner;
        if (player.Quest != quest || quest.Definition.Quest is not { } spec)
            return;

        var progress = setTo ?? quest.Progress + amount;
        if (progress == quest.Progress)
            return;

        quest.Progress = Math.Min(progress, spec.Goal);
        Raise(new QuestProgress(player.Index, quest.Id, quest.Progress, spec.Goal));
        if (quest.Progress < spec.Goal)
            return;

        player.Quest = null;
        Raise(new QuestCompleted(player.Index, quest.Id, quest.Definition.Id, spec.RewardId));
        if (Cards.TryGet(spec.RewardId, out var reward))
            AddToHand(player, reward);
    }

    #endregion

    #region C'Thun

    /// <summary>Whether the card is C'Thun (the "cthun" card group).</summary>
    public bool IsCthun(CardDefinition card) => Cards.Group(CardGroups.Cthun).Contains(card.Id);

    /// <summary>C'Thun's printed card, if the data has one.</summary>
    internal CardDefinition? CthunCard => Cards.GroupCards(CardGroups.Cthun).FirstOrDefault();

    /// <summary>The attack C'Thun has "wherever it is": printed plus the bonuses so far.</summary>
    public int CthunAttack(Player player) => (CthunCard?.Attack ?? 0) + player.CthunAttack;

    /// <summary>The health C'Thun has "wherever it is": printed plus the bonuses so far.</summary>
    public int CthunHealth(Player player) => (CthunCard?.Health ?? 0) + player.CthunHealth;

    /// <summary>Buffs every C'Thun of the player: in play, in hand, in the deck, and future copies.</summary>
    public void BuffCthun(Player player, int attack, int health, bool taunt)
    {
        player.CthunAttack += attack;
        player.CthunHealth += health;
        player.CthunTaunt |= taunt;
        Raise(new CthunBuffed(player.Index, attack, health, taunt));

        foreach (var card in player.Hand.Concat(player.Deck).Where(c => IsCthun(c.Definition)))
        {
            card.BuffAttack += attack;
            card.BuffHealth += health;
            if (taunt)
                card.ExtraKeywords |= Keyword.Taunt;
            if (player.Hand.Contains(card))
                Enchant(card.Enchantments, attack, health, taunt ? Keyword.Taunt : Keyword.None);
        }

        foreach (var minion in player.Board.Where(m => IsCthun(m.Definition)))
        {
            if (attack != 0 || health != 0)
                Buff(minion, attack, health);
            if (taunt)
                GiveKeywords(minion, Keyword.Taunt);
        }
    }

    /// <summary>A new C'Thun card gets the bonuses its owner collected so far.</summary>
    private void ApplyCthunBonuses(Card card)
    {
        if (!IsCthun(card.Definition))
            return;

        card.BuffAttack = card.Owner.CthunAttack;
        card.BuffHealth = card.Owner.CthunHealth;
        if (card.Owner.CthunTaunt)
            card.ExtraKeywords |= Keyword.Taunt;
    }

    #endregion

    #region Spells cast by effects

    /// <summary>
    /// Casts a spell for a player without playing it (Yogg-Saron, Tortollan Primalist,
    /// Grand Archivist): Choose One options and targets are picked at random. Secrets go
    /// into play if they can. Counts as casting a spell for "whenever you cast a spell".
    /// </summary>
    /// <param name="card">An existing card to cast (from the deck); a new one is made if null.</param>
    public void CastSpellRandomly(Player player, CardDefinition spell, Card? card = null) =>
        CastSpell(player, spell, card, forcedTarget: null);

    /// <summary>
    /// Casts a spell from an effect. With <paramref name="forcedTarget"/> it goes there if it can
    /// target it (The Voraxx, Lynessa Sunsorrow); otherwise the target is random.
    /// </summary>
    public void CastSpell(Player player, CardDefinition spell, Card? card, Character? forcedTarget,
        bool retainTarget = false, bool randomChoices = true)
    {
        if (Phase != GamePhase.Playing || spell.Type != CardType.Spell)
            return;

        card ??= Register(new Card(NextId(), spell, player) { CreatedBy = CurrentEffectCardId() });

        var played = spell;
        var options = GetOptions(spell);
        if (options.Count > 0)
        {
            if (ChoosesBoth(player))
            {
                ResolveOption(spell, null, out played, player);
            }
            else
            {
                var option = Rng.Pick(options);
                played = spell with
                {
                    Target = option.Target,
                    TargetFilter = option.TargetFilter,
                    TargetIf = option.TargetIf,
                    OnPlay = option.OnPlay,
                };
            }
        }

        Character? target = null;
        var takesTarget = played.Target != TargetType.None
                          && (played.TargetIf is null
                              || played.TargetIf.IsMet(new EffectContext(this, player, player.Hero, Target: null)));
        if (takesTarget)
        {
            var targets = GetValidTargets(played, player);
            if (forcedTarget is not null)
            {
                if (!retainTarget && !targets.Contains(forcedTarget))
                    return; // Lynessa: spells that can't target her now do nothing.
                targets = new[] { forcedTarget };
            }

            if (targets.Count == 0)
            {
                Raise(new SpellCastByEffect(player.Index, card.Id, spell.Id, null));
                return; // No target: the spell fizzles.
            }

            target = Rng.Pick(targets);
        }

        PrepareSpell(card);
        Raise(new SpellCastByEffect(player.Index, card.Id, spell.Id, target?.Id));
        player.SpellsCastThisGame++;
        player.SpellsCast.Add(spell);
        card.CastOn = target;
        CurrentSpellTarget = target;
        Fire(TriggerEvent.SpellCast, card);
        ResolvePending();
        target = CurrentSpellTarget;
        CurrentSpellTarget = null;
        card.CastOn = target;
        if (card.IsCountered)
            return;
        player.SpellsCastThisTurn++;

        // Spellbender and the like at the start of the Spell Text phase.
        CurrentSpellTarget = target;
        Fire(TriggerEvent.SpellText, card);
        ResolvePending();
        target = CurrentSpellTarget;
        CurrentSpellTarget = null;
        card.CastOn = target;

        RememberTargetedSpell(player, spell, target);
        if (spell.HasKeyword(Keyword.Secret))
        {
            if (player.Secrets.Count < Player.MaxSecrets && player.Secrets.All(s => s.Definition.Id != spell.Id))
            {
                card.Order = NextOrder();
                player.Secrets.Add(card);
                player.SecretsPlayedThisGame++;
                Raise(new SecretPlayed(player.Index, card.Id));
            }
        }
        else if (spell.Quest is not null)
        {
            if (player.Quest is null)
                StartQuest(player, card);
        }
        else
        {
            // Its Discovers and other choices are made at random; the player isn't asked.
            if (randomChoices) _randomChoices++;
            try
            {
                if (target is null || IsInPlay(target))
                    RunEffects(played.OnPlay, new EffectContext(this, player, card, target));
            }
            finally
            {
                if (randomChoices) _randomChoices--;
            }
        }

        Fire(TriggerEvent.AfterSpellCast, card);
        RepeatSpell(card, played, target);
    }

    /// <summary>Puts a card that was already taken out of the hand or deck onto the board.</summary>
    public Minion? SummonCard(Card card, int? position = null)
    {
        var player = card.Owner;
        if (player.IsBoardFull || card.Definition.Type != CardType.Minion)
            return null;

        return SummonFromCard(card, Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count));
    }

    /// <summary>Discards a specific card from the hand (Furnacefire Colossus).</summary>
    public void DiscardCard(Card card)
    {
        var player = card.Owner;
        if (!player.Hand.Remove(card))
            return;

        player.Discarded.Add(card.Definition);
        Raise(new CardDiscarded(player.Index, card.Id, card.Definition.Id));
        Enqueue("onDiscard", card, player, card.Definition.OnDiscard, card, position: null);
        Fire(TriggerEvent.Discarded, card);
    }

    /// <summary>Takes a minion off the board and shuffles a fresh copy into its controller's deck.</summary>
    public Card? ShuffleMinionIntoDeck(Minion minion)
    {
        var player = minion.Controller;
        if (!player.Board.Contains(minion))
            return null;

        RemoveFromBoard(minion);
        return ShuffleCardIntoDeck(player, minion.Definition);
    }

    /// <summary>Shows a card from a hand or deck to both players; it stays where it is.</summary>
    public void RevealCard(Card card) => Raise(new CardRevealed(card.Owner.Index, card.Id, card.Definition.Id));

    /// <summary>Destroys a card in a hand or deck, openly (Skulking Geist).</summary>
    public void DestroyCardInHandOrDeck(Card card, bool reveal = true)
    {
        var owner = card.Owner;
        var fromHand = owner.Hand.Remove(card);
        if (!fromHand && !owner.Deck.Remove(card))
            return;
        Raise(new CardDestroyed(owner.Index, card.Id, card.Definition.Id, fromHand) { Reveal = reveal });
    }

    /// <summary>Takes a card out of the deck without drawing it (Grand Archivist, Army of the Dead).</summary>
    public bool RemoveFromDeck(Card card) => card.Owner.Deck.Remove(card);

    /// <summary>King Togwaggle: the players swap decks; the cards change owner.</summary>
    public void SwapDecks()
    {
        var (first, second) = (Players[0], Players[1]);
        var firstDeck = first.Deck.ToList();
        var secondDeck = second.Deck.ToList();
        first.Deck.Clear();
        second.Deck.Clear();
        foreach (var card in secondDeck)
            first.Deck.Add(card.MoveTo(first));
        foreach (var card in firstDeck)
            second.Deck.Add(card.MoveTo(second));
        Raise(new DecksSwapped());
    }

    #endregion

    #region Turns

    /// <summary>The player takes another turn after this one (Time Warp).</summary>
    public void GiveExtraTurn(Player player, bool afterNextTurn = false)
    {
        if (afterNextTurn)
            player.DeferredExtraTurns++;
        else
            player.ExtraTurns++;
        Raise(new ExtraTurnGained(player.Index));
    }

    #endregion

    #region Cards that change in hand

    /// <summary>Shifter Zerus, Molten Blade, Shifting Scroll: become a random card at the start of the turn.</summary>
    private void ShiftCardsInHand(Player player)
    {
        foreach (var card in player.Hand.ToList())
        {
            if (card.MimicsEnemyHand || card.Definition.MimicsEnemyHand)
            {
                if (player.Opponent.Hand.Count > 0)
                {
                    var original = Rng.Pick(player.Opponent.Hand);
                    if (TransformInHand(card, original.Definition, original) is { } mimic) mimic.MimicsEnemyHand = true;
                }
                continue;
            }
            var filter = card.ShiftsInto ?? card.Definition.ShiftsInHand;
            if (filter is null)
                continue;

            var pool = RandomCardPool(filter);
            if (pool.Count == 0)
                continue;

            if (TransformInHand(card, Rng.Pick(pool), preserveProperties: !Rules.TransformedCardsLoseEnchantments) is { } shifted)
                shifted.ShiftsInto = filter;
        }
    }

    /// <summary>Shadow Reflection: cards that reflect plays become a copy of the card just played.</summary>
    private void ReflectPlay(Card played)
    {
        foreach (var card in played.Owner.Hand.Where(c => c.ReflectsPlays && c != played).ToList())
        {
            if (TransformInHand(card, played.Definition) is not { } copy)
                continue;
            copy.ExpiresAtTurnEnd = card.ExpiresAtTurnEnd;
            copy.ReflectsPlays = true;
        }
    }

    /// <summary>Unidentified cards become one of their variants when they reach the hand.</summary>
    private Card Identify(Card card)
    {
        // In the opening hand they stay unidentified until both mulligans are done.
        if (_choosingStartingHands)
            return card;

        var variants = card.Definition.IdentifyInHand
            .Select(id => Cards.TryGet(id, out var variant) ? variant : null)
            .OfType<CardDefinition>()
            .ToList();
        if (variants.Count == 0)
            return card;

        return TransformInHand(card, Rng.Pick(variants)) ?? card;
    }

    #endregion
}
