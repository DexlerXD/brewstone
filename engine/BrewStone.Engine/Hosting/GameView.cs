using System.Text.Json.Serialization;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Hosting;

/// <summary>
/// What one player is allowed to see of a game at one moment: a snapshot that doesn't
/// change and can be handed to another thread (the UI) or sent over the network.
/// The opponent's hand, deck and secrets are hidden unless <c>revealAll</c> was asked for.
/// </summary>
public sealed record GameView
{
    /// <summary>Whose eyes this view is for.</summary>
    public required int Viewer { get; init; }

    public required int Turn { get; init; }

    public required int CurrentPlayer { get; init; }

    public required GamePhase Phase { get; init; }

    /// <summary>With <see cref="GamePhase.Over"/>: the winner, or null for a draw.</summary>
    public int? Winner { get; init; }

    public bool CheatsUsed { get; init; }

    public required IReadOnlyList<PlayerView> Players { get; init; }

    [JsonIgnore]
    public PlayerView Me => Players[Viewer];

    [JsonIgnore]
    public PlayerView Opponent => Players[1 - Viewer];

    /// <summary>It's the viewer's turn and the game is on.</summary>
    [JsonIgnore]
    public bool IsMyTurn => Phase == GamePhase.Playing && CurrentPlayer == Viewer;

    /// <summary>Finds a hero or minion on either side.</summary>
    public CharacterView? FindCharacter(int id)
    {
        foreach (var player in Players)
        {
            if (player.Hero.Id == id)
                return player.Hero;
            foreach (var minion in player.Board)
            {
                if (minion.Id == id)
                    return minion;
            }
        }

        return null;
    }

    public static GameView Build(Game game, int viewer, bool revealAll = false) => new()
    {
        Viewer = viewer,
        Turn = game.Turn,
        CurrentPlayer = game.CurrentPlayer.Index,
        Phase = game.Phase,
        Winner = game.Phase == GamePhase.Over ? game.Winner?.Index : null,
        CheatsUsed = game.CheatsUsed,
        Players = game.Players.Select(p => PlayerView.Build(game, p, revealAll || p.Index == viewer)).ToList(),
    };
}

/// <summary>Printed card: what the card says, before anything in the game changed it.</summary>
public sealed record CardInfo(
    string Id,
    string Name,
    string Text,
    CardType Type,
    CardClass Class,
    Rarity Rarity,
    Race Race,
    string Set,
    int Cost,
    int Attack,
    int Health,
    int Durability)
{
    public static CardInfo From(CardDefinition card) => new(
        card.Id, card.Name, card.Text, card.Type, card.Class, card.Rarity, card.Race, card.Set,
        card.Cost, card.Attack, card.Health, card.Durability);
}

public sealed record PlayerView
{
    public required int Index { get; init; }

    public required string Name { get; init; }

    public required CardClass Class { get; init; }

    public required HeroView Hero { get; init; }

    public required IReadOnlyList<MinionView> Board { get; init; }

    /// <summary>Cards in hand. Hidden cards have <see cref="HandCardView.Card"/> == null.</summary>
    public required IReadOnlyList<HandCardView> Hand { get; init; }

    public required int DeckCount { get; init; }

    public required int Mana { get; init; }

    public required int MaxMana { get; init; }

    /// <summary>Crystals locked by last turn's Overload.</summary>
    public required int LockedMana { get; init; }

    /// <summary>Crystals that will be locked next turn.</summary>
    public required int Overload { get; init; }

    public required int SpellDamage { get; init; }

    /// <summary>Size of the next Jade Golem ({0} in card text).</summary>
    public required int NextJade { get; init; }

    public required int Fatigue { get; init; }

    public WeaponView? Weapon { get; init; }

    /// <summary>Secrets. Hidden ones only show their class.</summary>
    public required IReadOnlyList<SecretView> Secrets { get; init; }

    /// <summary>The active Quest (visible to both players).</summary>
    public QuestView? Quest { get; init; }

    /// <summary>What C'Thun has "wherever it is" (null if the player never buffed it).</summary>
    public int? CthunAttack { get; init; }

    public int? CthunHealth { get; init; }

    public required HeroPowerView HeroPower { get; init; }

    internal static PlayerView Build(Game game, Player player, bool visible)
    {
        var isCurrent = game.Phase == GamePhase.Playing && game.CurrentPlayer == player;
        return new PlayerView
        {
            Index = player.Index,
            Name = player.Name,
            Class = player.Hero.Definition.Class,
            Hero = HeroView.Build(game, player.Hero, isCurrent),
            Board = player.Board.Select(m => MinionView.Build(game, m, isCurrent)).ToList(),
            Hand = player.Hand.Select(c => HandCardView.Build(game, c, visible, isCurrent)).ToList(),
            DeckCount = player.Deck.Count,
            Mana = player.Mana,
            MaxMana = player.MaxMana,
            LockedMana = player.LockedMana,
            Overload = player.Overload,
            SpellDamage = player.SpellDamage,
            NextJade = Math.Min(player.JadeGolems + 1, 30),
            Fatigue = player.Fatigue,
            Weapon = player.Weapon is { } weapon
                ? new WeaponView(weapon.Id, CardInfo.From(weapon.Definition), weapon.Attack, weapon.Durability, weapon.Keywords)
                {
                    Enchantments = EnchantmentView.From(game, weapon.Enchantments, weapon.Keywords),
                }
                : null,
            Secrets = player.Secrets
                .Select(s => new SecretView(s.Id, s.Definition.Class, visible ? CardInfo.From(s.Definition) : null))
                .ToList(),
            HeroPower = HeroPowerView.Build(game, player, isCurrent),
            Quest = player.Quest is { Definition.Quest: { } spec } quest
                ? new QuestView(quest.Id, CardInfo.From(quest.Definition), quest.Progress, spec.Goal)
                : null,
            CthunAttack = player.CthunAttack != 0 || player.CthunHealth != 0 ? game.CthunAttack(player) : null,
            CthunHealth = player.CthunAttack != 0 || player.CthunHealth != 0 ? game.CthunHealth(player) : null,
        };
    }
}

/// <summary>A hero or a minion in play.</summary>
public abstract record CharacterView
{
    public required int Id { get; init; }

    public required int Owner { get; init; }

    public required CardInfo Card { get; init; }

    public required int Attack { get; init; }

    public required int Health { get; init; }

    public required int MaxHealth { get; init; }

    [JsonIgnore]
    public bool IsDamaged => Health < MaxHealth;

    public required bool Frozen { get; init; }

    public required bool Immune { get; init; }

    /// <summary>Can attack right now (the owner's turn, not exhausted or frozen).</summary>
    public required bool CanAttack { get; init; }

    /// <summary>What it may attack right now (empty unless <see cref="CanAttack"/>).</summary>
    public required IReadOnlyList<int> AttackTargets { get; init; }

    /// <summary>What effects and auras changed on it, by card.</summary>
    public IReadOnlyList<EnchantmentView> Enchantments { get; init; } = Array.Empty<EnchantmentView>();
}

public sealed record HeroView : CharacterView
{
    public required int Armor { get; init; }

    public bool Stealth { get; init; }

    internal static HeroView Build(Game game, Hero hero, bool isCurrent)
    {
        var canAttack = isCurrent && hero.CanAttack;
        return new HeroView
        {
            Id = hero.Id,
            Owner = hero.Controller.Index,
            Card = CardInfo.From(hero.Definition),
            Attack = hero.Attack,
            Health = hero.Health,
            MaxHealth = hero.MaxHealth,
            Frozen = hero.IsFrozen,
            Immune = hero.IsImmune,
            CanAttack = canAttack,
            AttackTargets = canAttack ? game.GetValidAttackTargets(hero).Select(t => t.Id).ToList() : Array.Empty<int>(),
            Armor = hero.Armor,
            Stealth = hero.IsStealthed,
            Enchantments = EnchantmentView.From(game, hero.Enchantments),
        };
    }
}

public sealed record MinionView : CharacterView
{
    public required Keyword Keywords { get; init; }

    public required bool Silenced { get; init; }

    /// <summary>Summoning sick without Charge or Rush: "zzz".</summary>
    public required bool Sleeping { get; init; }

    public required bool HasDeathrattle { get; init; }

    /// <summary>Has a trigger or aura (the lightning bolt icon in Hearthstone).</summary>
    public required bool HasTrigger { get; init; }

    public required int SpellDamage { get; init; }

    /// <summary>Dormant or permanent: can't attack or be affected (The Darkness, Nether Portal).</summary>
    public bool Dormant { get; init; }

    internal static MinionView Build(Game game, Minion minion, bool isCurrent)
    {
        var canAttack = isCurrent && minion.CanAttack;
        return new MinionView
        {
            Id = minion.Id,
            Owner = minion.Controller.Index,
            Card = CardInfo.From(minion.Definition),
            Attack = minion.Attack,
            Health = minion.Health,
            MaxHealth = minion.MaxHealth,
            Frozen = minion.IsFrozen,
            Immune = minion.IsImmune,
            CanAttack = canAttack,
            AttackTargets = canAttack ? game.GetValidAttackTargets(minion).Select(t => t.Id).ToList() : Array.Empty<int>(),
            Keywords = minion.AllKeywords,
            Silenced = minion.IsSilenced,
            Sleeping = minion.IsSummoningSick && !minion.HasKeyword(Keyword.Charge)
                && !minion.HasKeyword(Keyword.Rush) && !minion.HasKeyword(Keyword.CantAttack),
            HasDeathrattle = minion.Deathrattle.Count > 0,
            HasTrigger = minion.Triggers.Count > 0 || minion.Auras.Count > 0,
            SpellDamage = minion.SpellDamage,
            Dormant = minion.IsDormant,
            Enchantments = EnchantmentView.From(game, minion.Enchantments.Concat(minion.AuraEnchantments), minion.AllKeywords),
        };
    }
}

/// <summary>A Choose One option, or a card/hero power without options.</summary>
/// <param name="Playable">Can be picked right now (a target exists if it needs one).</param>
public sealed record PlayOption(CardInfo? Card, bool Playable, Targeting Targeting);

public sealed record HandCardView
{
    public required int Id { get; init; }

    /// <summary>Null for a card the viewer can't see.</summary>
    public CardInfo? Card { get; init; }

    /// <summary>Cost right now, with every modifier.</summary>
    public int Cost { get; init; }

    /// <summary>Minion stats including buffs it got in hand.</summary>
    public int Attack { get; init; }

    public int Health { get; init; }

    /// <summary>Current hand keywords, including transient auras.</summary>
    public Keyword Keywords { get; init; }

    public bool Playable { get; init; }

    /// <summary>A deterministic, target-independent play bonus is currently active.</summary>
    public bool ConditionalEffectActive { get; init; }

    /// <summary>Ids of friendly minions this card can fuse with this turn.</summary>
    public IReadOnlyList<int> MagneticTargets { get; init; } = Array.Empty<int>();

    /// <summary>Choose One options; empty for normal cards.</summary>
    public IReadOnlyList<PlayOption> Options { get; init; } = Array.Empty<PlayOption>();

    /// <summary>Target choice for a card without options.</summary>
    public Targeting Targeting { get; init; } = Targeting.None;

    /// <summary>The card that made this one, when it didn't come from the deck ("Created by Babbling Book").</summary>
    public CardInfo? CreatedBy { get; init; }

    /// <summary>What effects changed on the card in hand, by card (Grimestreet Outfitter's +1/+1).</summary>
    public IReadOnlyList<EnchantmentView> Enchantments { get; init; } = Array.Empty<EnchantmentView>();

    /// <summary>Progress towards the card's next upgrade in hand (Spellstones: 1 of 3 Armor); null if it has none.</summary>
    public int? UpgradeProgress { get; init; }

    public int? UpgradeGoal { get; init; }

    [JsonIgnore]
    public bool IsHidden => Card is null;

    private static bool PreviewSafe(Cards.Effects.Condition condition) => !condition.UsesTarget && condition switch
    {
        Cards.Effects.ChanceCondition => false,
        Cards.Effects.NotCondition negated => PreviewSafe(negated.Inner),
        Cards.Effects.AllCondition all => all.Conditions.All(PreviewSafe),
        _ => true,
    };

    private static bool PreviewMet(Cards.Effects.Condition condition, Cards.Effects.EffectContext context, Card card)
    {
        if (condition is Cards.Effects.AllCondition all)
            return all.Conditions.All(c => PreviewMet(c, context, card));
        if (condition is Cards.Effects.NotCondition negated)
            return !PreviewMet(negated.Inner, context, card);
        if (condition is Cards.Effects.ControlCondition control && !control.Other
            && control.Player == Cards.PlayerSelector.Friendly && card.Definition.Type == CardType.Minion)
        {
            var definition = card.Definition with { Attack = card.Definition.Attack + card.BuffAttack, Health = card.Definition.Health + card.BuffHealth };
            var count = context.Controller.Board.Count(m => control.Filter is null || control.Filter.Matches(m));
            if (control.Filter is null || control.Filter.Matches(definition)) count++;
            return count >= control.Min;
        }
        return condition.IsMet(context);
    }

    // Conditions are reference types. Compare their declarative values, including nested guards,
    // without evaluating them (which could consume RNG or depend on the current state).
    private static bool SameCondition(Cards.Effects.Condition a, Cards.Effects.Condition b)
    {
        if (a.GetType() != b.GetType()) return false;
        if (a is Cards.Effects.NotCondition na && b is Cards.Effects.NotCondition nb)
            return SameCondition(na.Inner, nb.Inner);
        if (a is Cards.Effects.AllCondition aa && b is Cards.Effects.AllCondition ab)
            return aa.Conditions.All(c => ab.Conditions.Any(other => SameCondition(c, other)))
                && ab.Conditions.All(c => aa.Conditions.Any(other => SameCondition(c, other)));
        return System.Text.Json.JsonSerializer.Serialize(a, a.GetType())
            == System.Text.Json.JsonSerializer.Serialize(b, b.GetType());
    }

    private static bool HasActivePlayCondition(Game game, Card card)
    {
        var context = new Cards.Effects.EffectContext(game, card.Owner, card, null);
        if (card.Definition.HighlightIf is { } explicitCondition)
            return PreviewSafe(explicitCondition) && PreviewMet(explicitCondition, context, card);

        var conditions = card.Definition.OnPlay.Select(e => e.If)
            .Append(card.Definition.TargetIf).OfType<Cards.Effects.Condition>().ToList();
        // "If X: bonus; if not X: normal effect" is one conditional ability, not two bonuses.
        // A standalone negative guard (e.g. "if no other minions") is still a valid bonus.
        return conditions.Any(c => !(c is Cards.Effects.NotCondition fallback
                && conditions.Any(other => SameCondition(fallback.Inner, other)))
            && PreviewSafe(c) && PreviewMet(c, context, card));
    }

    internal static HandCardView Build(Game game, Card card, bool visible, bool isCurrent)
    {
        if (!visible)
            return new HandCardView { Id = card.Id };

        var definition = card.Definition;
        var playable = isCurrent && game.CanPlayCard(card.Id);
        var upgrade = definition.HandTriggers.SelectMany(t => t.Effects).OfType<Cards.Effects.TransformInHandEffect>()
            .FirstOrDefault(e => e.After > 1);
        var options = game.GetOptions(definition)
            .Select((option, index) =>
            {
                var targeting = playable ? game.GetPlayTargeting(card.Id, index) : Targeting.None;
                return new PlayOption(CardInfo.From(option), playable && targeting.IsPossible, targeting);
            })
            .ToList();

        return new HandCardView
        {
            Id = card.Id,
            Card = CardInfo.From(definition),
            Keywords = game.GetCardKeywords(card),
            Cost = game.GetCost(card),
            Attack = definition.Attack + card.BuffAttack,
            Health = (definition.Type == CardType.Weapon ? definition.Durability : definition.Health) + card.BuffHealth,
            Playable = playable && (options.Count == 0 || options.Any(o => o.Playable)),
            ConditionalEffectActive = HasActivePlayCondition(game, card),
            MagneticTargets = playable ? game.GetMagneticTargets(card).Select(m => m.Id).ToArray() : Array.Empty<int>(),
            Options = options,
            Targeting = playable && options.Count == 0 ? game.GetPlayTargeting(card.Id) : Targeting.None,
            Enchantments = EnchantmentView.From(game, card.Enchantments.Concat(game.HandAuraEnchantments(card))),
            CreatedBy = card.CreatedBy is { } maker && game.Cards.TryGet(maker, out var makerCard) ? CardInfo.From(makerCard) : null,
            UpgradeProgress = upgrade is null ? null : card.Progress,
            UpgradeGoal = upgrade?.After,
        };
    }
}

public sealed record WeaponView(int Id, CardInfo Card, int Attack, int Durability, Keyword Keywords)
{
    public IReadOnlyList<EnchantmentView> Enchantments { get; init; } = Array.Empty<EnchantmentView>();
}

/// <summary>
/// A change on a minion, hero, weapon or card in hand and the card that made it, shown next to the
/// card like Hearthstone's enchantments ("Murloc Warleader: +2 Attack").
/// </summary>
/// <param name="Health">Health, or Durability for a weapon.</param>
/// <param name="Count">How many times the same card made the same change (×2).</param>
/// <param name="Deathrattle">Gave a Deathrattle; <paramref name="DeathrattleSource"/> is whose, when it's another card's.</param>
public sealed record EnchantmentView(
    CardInfo Source,
    int Attack,
    int Health,
    Keyword Keywords,
    int? SetAttack,
    int? SetHealth,
    bool ThisTurn,
    bool FromAura,
    int Count,
    bool Deathrattle = false,
    CardInfo? DeathrattleSource = null)
{
    /// <param name="has">Keywords it has now: a lost Divine Shield isn't shown any more.</param>
    internal static IReadOnlyList<EnchantmentView> From(Game game, IEnumerable<Enchantment> enchantments, Keyword has = (Keyword)~0) =>
        enchantments
            .Where(e => game.Cards.TryGet(e.SourceCardId, out _))
            .Select(e => new EnchantmentView(CardInfo.From(game.Cards.Get(e.SourceCardId)), e.Attack, e.Health, e.Keywords & has,
                e.SetAttack, e.SetHealth, e.ThisTurn, e.FromAura, e.Count, e.Deathrattle,
                e.DeathrattleCardId is { } id && game.Cards.TryGet(id, out var donor) ? CardInfo.From(donor) : null))
            .Where(e => e.Attack != 0 || e.Health != 0 || e.Keywords != Keyword.None || e.SetAttack is not null
                        || e.SetHealth is not null || e.Deathrattle)
            .ToList();
}

/// <summary>A Quest in play and how far it got.</summary>
public sealed record QuestView(int Id, CardInfo Card, int Progress, int Goal);

/// <summary>A secret; <see cref="Card"/> is null when hidden.</summary>
public sealed record SecretView(int Id, CardClass Class, CardInfo? Card);

public sealed record HeroPowerView
{
    public required CardInfo Card { get; init; }

    public required int Cost { get; init; }

    public required bool UsedThisTurn { get; init; }

    public required bool Usable { get; init; }

    /// <summary>A passive Hero Power works by itself and is never used (Death's Shadow).</summary>
    public bool Passive { get; init; }

    /// <summary>Hero Powers are disabled right now (Mindbreaker).</summary>
    public bool Disabled { get; init; }

    public IReadOnlyList<PlayOption> Options { get; init; } = Array.Empty<PlayOption>();

    public Targeting Targeting { get; init; } = Targeting.None;

    internal static HeroPowerView Build(Game game, Player player, bool isCurrent)
    {
        var pending = game.StartingPowerChangesPending ? player.StartingPowerChanges.FirstOrDefault() : null;
        var power = pending is null ? player.HeroPower : game.Cards.Get(pending.BeforePowerId);
        var cost = pending?.BeforeCost ?? game.GetHeroPowerCost(player);
        var canUse = isCurrent && !player.HeroPowerUsedThisTurn && cost <= player.Mana
                     && !Game.IsPassive(power) && !game.HasFlag(player, PlayerFlag.HeroPowersDisabled)
                     && !(Game.NeedsBoardSpace(power) && player.IsBoardFull);
        var options = game.GetOptions(power)
            .Select((option, index) =>
            {
                var targeting = canUse ? game.GetHeroPowerTargeting(index) : Targeting.None;
                return new PlayOption(CardInfo.From(option), canUse && targeting.IsPossible, targeting);
            })
            .ToList();
        var targeting = canUse && options.Count == 0 ? game.GetHeroPowerTargeting() : Targeting.None;

        return new HeroPowerView
        {
            Card = CardInfo.From(power),
            Cost = cost,
            UsedThisTurn = player.HeroPowerUsedThisTurn,
            Usable = canUse && (options.Count > 0 ? options.Any(o => o.Playable) : targeting.IsPossible),
            Options = options,
            Targeting = targeting,
            Passive = Game.IsPassive(power),
            Disabled = game.HasFlag(player, PlayerFlag.HeroPowersDisabled),
        };
    }
}
