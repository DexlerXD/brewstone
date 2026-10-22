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

public sealed record CardDrawn(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

/// <summary>A card was drawn into a full hand and destroyed.</summary>
public sealed record CardBurned(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record CardDiscarded(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record CardAddedToHand(int PlayerIndex, int CardId, string CardDefinitionId) : GameEvent;

public sealed record FatigueDamage(int PlayerIndex, int Amount) : GameEvent;

public sealed record ManaGained(int PlayerIndex, int Amount) : GameEvent;

public sealed record CardPlayed(int PlayerIndex, int CardId, string CardDefinitionId, int? TargetId) : GameEvent;

public sealed record MinionSummoned(int PlayerIndex, int MinionId, string CardDefinitionId, int Position) : GameEvent;

public sealed record HeroPowerUsed(int PlayerIndex, string CardDefinitionId, int? TargetId) : GameEvent;

public sealed record AttackDeclared(int AttackerId, int DefenderId) : GameEvent;

public sealed record DamageDealt(int? SourceId, int TargetId, int Amount) : GameEvent;

public sealed record MinionDied(int PlayerIndex, int MinionId, string CardDefinitionId) : GameEvent;

/// <summary>WinnerIndex is null when the game is a draw.</summary>
public sealed record GameOver(int? WinnerIndex) : GameEvent;
