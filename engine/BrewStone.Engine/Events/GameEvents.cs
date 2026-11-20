namespace BrewStone.Engine.Events;

/// <summary>
/// Everything that happens in a game is reported as an event.
/// The Godot client will animate these; tests assert on them;
/// the network layer will send them to clients.
/// </summary>
public abstract record GameEvent;

public sealed record GameStarted(int FirstPlayerIndex, ulong Seed) : GameEvent;

public sealed record TurnStarted(int PlayerIndex, int Turn) : GameEvent;

public sealed record TurnEnded(int PlayerIndex) : GameEvent;

/// <summary>A player replaced these cards of the starting hand (ids of the cards put back).</summary>
public sealed record MulliganDone(int PlayerIndex, IReadOnlyList<int> ReplacedCardIds) : GameEvent
{
    public bool Equals(MulliganDone? other) =>
        other is not null && PlayerIndex == other.PlayerIndex && ReplacedCardIds.SequenceEqual(other.ReplacedCardIds);

    public override int GetHashCode() => HashCode.Combine(PlayerIndex, ReplacedCardIds.Count);

    public override string ToString() => $"MulliganDone {{ PlayerIndex = {PlayerIndex}, ReplacedCardIds = [{string.Join(", ", ReplacedCardIds)}] }}";
}

/// <summary>A player picked option <paramref name="Chosen"/> (an index) out of <paramref name="Options"/>.</summary>
public sealed record ChoiceMade(int PlayerIndex, ChoiceKind Kind, IReadOnlyList<string> Options, int Chosen) : GameEvent
{
    public bool Equals(ChoiceMade? other) =>
        other is not null && PlayerIndex == other.PlayerIndex && Kind == other.Kind && Chosen == other.Chosen
        && Options.SequenceEqual(other.Options);

    public override int GetHashCode() => HashCode.Combine(PlayerIndex, Kind, Chosen);

    public override string ToString() =>
        $"ChoiceMade {{ PlayerIndex = {PlayerIndex}, Kind = {Kind}, Options = [{string.Join(", ", Options)}], Chosen = {Chosen} }}";
}

public sealed record CardDrawn(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

/// <summary>A card was drawn or generated into a full hand and destroyed.</summary>
public sealed record CardBurned(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record CardDiscarded(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record CardAddedToHand(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record FatigueDamage(int PlayerIndex, int Amount) : GameEvent;

public sealed record ManaGained(int PlayerIndex, int Amount) : GameEvent;

public sealed record CardPlayed(int PlayerIndex, int CardId, string CardDefinitionId, int? TargetId) : GameEvent
{
    /// <summary>The card that made the played one, if it didn't come from the deck ("Created by ...").</summary>
    public string? CreatedBy { get; init; }

    /// <summary>The card's own text when it isn't the printed one (a Kazakus Potion, a Zombeast).</summary>
    public string? Text { get; init; }
}

public sealed record MinionSummoned(int PlayerIndex, int MinionId, string CardDefinitionId, int Position) : GameEvent;

public sealed record HeroPowerUsed(int PlayerIndex, string CardDefinitionId, int? TargetId) : GameEvent;

public sealed record AttackDeclared(int AttackerId, int DefenderId) : GameEvent;

/// <summary>Amount includes damage absorbed by armor.</summary>
public sealed record DamageDealt(int? SourceId, int TargetId, int Amount) : GameEvent;

public sealed record Healed(int? SourceId, int TargetId, int Amount) : GameEvent;

public sealed record ArmorGained(int PlayerIndex, int Amount) : GameEvent;

public sealed record DivineShieldLost(int MinionId) : GameEvent;

public sealed record StealthLost(int MinionId) : GameEvent;

public sealed record CharacterFrozen(int CharacterId) : GameEvent;

public sealed record CharacterThawed(int CharacterId) : GameEvent;

public sealed record MinionSilenced(int MinionId) : GameEvent;

/// <summary>Attack/health changed by a buff. ThisTurn buffs wear off at the end of the turn.</summary>
public sealed record CharacterBuffed(int CharacterId, int Attack, int Health, bool ThisTurn) : GameEvent;

public sealed record KeywordsGained(int MinionId, string Keywords) : GameEvent;

/// <summary>A minion's trigger or deathrattle starts resolving (for highlighting it in the UI).</summary>
public sealed record EffectTriggered(int SourceId, string Kind) : GameEvent;

public sealed record MinionDied(int PlayerIndex, int MinionId, string CardDefinitionId) : GameEvent;

public sealed record WeaponEquipped(int PlayerIndex, int WeaponId, string CardDefinitionId) : GameEvent;

public sealed record WeaponDurabilityLost(int WeaponId, int Durability) : GameEvent;

public sealed record WeaponDestroyed(int PlayerIndex, int WeaponId, string CardDefinitionId) : GameEvent;

public sealed record MinionTransformed(int PlayerIndex, int OldMinionId, int NewMinionId, string CardDefinitionId) : GameEvent;

/// <summary>A minion left the board without dying (Lord Jaraxxus becoming the hero).</summary>
public sealed record MinionRemoved(int PlayerIndex, int MinionId) : GameEvent;

public sealed record CardTransformedInHand(int PlayerIndex, int OldCardId, int NewCardId, string CardDefinitionId) : GameEvent;

public sealed record SecretPlayed(int PlayerIndex, int CardId) : GameEvent;

/// <summary>A Secret triggered: now everyone sees what it was.</summary>
public sealed record SecretRevealed(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent
{
    public string? CreatedBy { get; init; }
}

public sealed record CardCastWhenDrawn(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record SecretDestroyed(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record SpellCountered(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record AttackRedirected(int AttackerId, int NewDefenderId) : GameEvent;

public sealed record CardCostChanged(int PlayerIndex, int CardId, int Amount) : GameEvent;

public sealed record KeywordsLost(int MinionId, string Keywords) : GameEvent;

public sealed record StatsSet(int CharacterId, int? Attack, int? Health) : GameEvent;

public sealed record CardBuffedInHand(int PlayerIndex, int CardId, int Attack, int Health) : GameEvent;

public sealed record HeroPowerReplaced(int PlayerIndex, string HeroPowerId) : GameEvent;

public sealed record MinionReturnedToHand(int PlayerIndex, int MinionId, string CardDefinitionId) : GameEvent;

public sealed record CardShuffledIntoDeck(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record WeaponChanged(int WeaponId, int Attack, int Durability) : GameEvent;

public sealed record ManaCrystalsGained(int PlayerIndex, int Amount, bool Empty) : GameEvent;

public sealed record HeroReplaced(int PlayerIndex, int HeroId, string CardDefinitionId, string HeroPowerId) : GameEvent;

public sealed record MinionControlChanged(int MinionId, int NewPlayerIndex) : GameEvent;

public sealed record ManaCrystalsDestroyed(int PlayerIndex, int Amount) : GameEvent;

/// <summary>A card that only lasted this turn left the hand (Unstable Evolution's copy).</summary>
public sealed record CardExpired(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

/// <summary>A minion went dormant (The Darkness, Sherazin) or woke up.</summary>
public sealed record DormancyChanged(int MinionId, bool Dormant) : GameEvent;

/// <summary>A Magnetic minion was fused to a friendly Mech, transferring stats and abilities.</summary>
public sealed record MinionMagnetized(int PlayerIndex, int MagneticCardId, int TargetMinionId, string CardDefinitionId) : GameEvent;

/// <summary>A Quest was started; its progress is shown with <see cref="QuestProgress"/>.</summary>
public sealed record QuestStarted(int PlayerIndex, int CardId, string CardDefinitionId, int Goal) : GameEvent;

public sealed record QuestProgress(int PlayerIndex, int CardId, int Progress, int Goal) : GameEvent;

public sealed record QuestCompleted(int PlayerIndex, int CardId, string CardDefinitionId, string RewardId) : GameEvent;

/// <summary>A spell was cast by an effect rather than played from hand (Yogg-Saron, Grand Archivist).</summary>
public sealed record SpellCastByEffect(int PlayerIndex, int CardId, string CardDefinitionId, int? TargetId) : GameEvent;

/// <summary>A past battlecry is about to resolve again, with its newly chosen target (Shudderwock).</summary>
public sealed record BattlecryRepeated(int PlayerIndex, int SourceId, string CardDefinitionId, int? TargetId) : GameEvent;

/// <summary>Bonuses for C'Thun "wherever it is".</summary>
public sealed record CthunBuffed(int PlayerIndex, int Attack, int Health, bool Taunt) : GameEvent;

/// <summary>A player gets an extra turn.</summary>
public sealed record ExtraTurnGained(int PlayerIndex) : GameEvent;

/// <summary>Players swapped decks (King Togwaggle).</summary>
public sealed record DecksSwapped : GameEvent;

/// <summary>A card from a hand or a deck is shown to both players (Raven Familiar, Spiteful Summoner).</summary>
public sealed record CardRevealed(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

/// <summary>A card in a hand or a deck was destroyed in front of both players (Skulking Geist).</summary>
public sealed record CardDestroyed(int PlayerIndex, int CardId, string CardDefinitionId, bool FromHand) : GameEvent
{
    /// <summary>False for concealed hand replacement (Azalina); ordinary destruction reveals the card.</summary>
    public bool Reveal { get; init; } = true;
}

/// <summary>A debug action was used (see Game.Debug*).</summary>
public sealed record CheatUsed(int PlayerIndex, string What) : GameEvent;

/// <summary>WinnerIndex is null when the game is a draw.</summary>
public sealed record GameOver(int? WinnerIndex) : GameEvent;

/// <summary>Public presentation of a successful starting-deck power change, after both mulligans.</summary>
public sealed record StartingHeroPowerChanged(int PlayerIndex, string SourceCardId, string BeforePowerId,
    int BeforeCost, string AfterPowerId, int AfterCost) : GameEvent;
