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
    public const string CthunId = "OG_280";

    /// <summary>Minions that died this turn, on both sides (Wicked Skeleton).</summary>
    internal int MinionsDiedThisTurn { get; set; }

    /// <summary>The target of the spell being cast, while its "when a spell is cast" triggers resolve (Spellbender).</summary>
    internal Character? CurrentSpellTarget { get; set; }

    #region Player auras

    /// <summary>Flags that apply to everyone, whoever controls the minion.</summary>
    private static bool IsGlobal(PlayerFlag flag) => flag is PlayerFlag.HeroPowersDisabled or PlayerFlag.RandomTargets;

    /// <summary>How many active sources give the player this rule (Prophet Velen stacks).</summary>
    public int CountFlag(Player player, PlayerFlag flag)
    {
        var count = player.TemporaryFlags.Contains(flag) ? 1 : 0;
        var minions = IsGlobal(flag) ? AllMinions : player.Board;
        foreach (var minion in minions)
        {
            if (!minion.IsSilenced && !minion.IsDormant && !minion.IsMortallyWounded)
                count += minion.Definition.PlayerAuras.Count(f => f == flag);
        }

        return count;
    }

    public bool HasFlag(Player player, PlayerFlag flag) => CountFlag(player, flag) > 0;

    /// <summary>Prophet Velen: spells and the Hero Power deal and restore double (per Velen).</summary>
    internal int SpellMultiplier(EffectContext ctx) =>
        ctx.IsSpell || ctx.IsHeroPower ? 1 << Math.Min(4, CountFlag(ctx.Controller, PlayerFlag.DoubleSpellAndPower)) : 1;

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

    /// <summary>The attack C'Thun has "wherever it is": printed plus the bonuses so far.</summary>
    public int CthunAttack(Player player) =>
        (Cards.TryGet(CthunId, out var cthun) ? cthun.Attack : 6) + player.CthunAttack;

    /// <summary>Buffs every C'Thun of the player: in play, in hand, in the deck, and future copies.</summary>
    public void BuffCthun(Player player, int attack, int health, bool taunt)
    {
        player.CthunAttack += attack;
        player.CthunHealth += health;
        player.CthunTaunt |= taunt;
        Raise(new CthunBuffed(player.Index, attack, health, taunt));

        foreach (var card in player.Hand.Concat(player.Deck).Where(c => c.Definition.Id == CthunId))
        {
            card.BuffAttack += attack;
            card.BuffHealth += health;
            if (taunt)
                card.ExtraKeywords |= Keyword.Taunt;
        }

        foreach (var minion in player.Board.Where(m => m.Definition.Id == CthunId))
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
        if (card.Definition.Id != CthunId)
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
    public void CastSpellRandomly(Player player, CardDefinition spell, Card? card = null)
    {
        if (Phase != GamePhase.Playing || spell.Type != CardType.Spell)
            return;

        card ??= Register(new Card(NextId(), spell, player));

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
            if (targets.Count == 0)
            {
                Raise(new SpellCastByEffect(player.Index, card.Id, spell.Id, null));
                return; // No target: the spell fizzles.
            }

            target = Rng.Pick(targets);
        }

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

        if (spell.HasKeyword(Keyword.Secret))
        {
            if (player.Secrets.Count < Player.MaxSecrets && player.Secrets.All(s => s.Definition.Id != spell.Id))
            {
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
            RunEffects(played.OnPlay, new EffectContext(this, player, card, target));
        }

        Fire(TriggerEvent.AfterSpellCast, card);
    }

    /// <summary>Resolves what's pending and removes the dead, in the middle of an effect (between Yogg-Saron's spells).</summary>
    internal void SettleNow() => Settle();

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
            var filter = card.ShiftsInto ?? card.Definition.ShiftsInHand;
            if (filter is null)
                continue;

            var pool = RandomCardPool(filter);
            if (pool.Count == 0)
                continue;

            if (TransformInHand(card, Rng.Pick(pool)) is { } shifted)
                shifted.ShiftsInto = filter;
        }
    }

    /// <summary>Unidentified cards become one of their variants when they reach the hand.</summary>
    private Card Identify(Card card)
    {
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
