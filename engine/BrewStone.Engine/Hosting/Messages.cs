using System.Text.Json.Serialization;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Hosting;

/// <summary>
/// Something a player asks the game to do. Commands are plain data so they can come
/// from the UI on another thread, from a bot, or over the network.
/// </summary>
public abstract record Command
{
    /// <summary>Who sends it. The session refuses commands from the wrong player.</summary>
    public required int Player { get; init; }
}

public sealed record PlayCardCommand(int CardId, int? TargetId = null, int? Position = null, int? Option = null) : Command
{
    public bool Magnetize { get; init; }
}

public sealed record AttackCommand(int AttackerId, int DefenderId) : Command;

public sealed record HeroPowerCommand(int? TargetId = null, int? Option = null) : Command;

public sealed record EndTurnCommand : Command;

public sealed record ConcedeCommand : Command;

/// <summary>Asks for fresh views (and the pending prompt, if any) without doing anything.</summary>
public sealed record RefreshCommand : Command;

/// <summary>Answer to a <see cref="MulliganPrompt"/>: ids of the cards to replace.</summary>
public sealed record MulliganAnswer(IReadOnlyList<int> Replace) : Command;

/// <summary>Answer to a <see cref="ChoicePrompt"/>: index of the picked option.</summary>
public sealed record ChoiceAnswer(int Index) : Command;

public enum DebugAction
{
    AddToHand,
    Summon,
    FillMana,
    Draw,
}

/// <summary>Debug actions; only accepted when the session allows cheats.</summary>
public sealed record DebugCommand(DebugAction Action, string? CardId = null, int? TargetPlayer = null) : Command;

/// <summary>A decision the game is waiting for in the middle of things.</summary>
public abstract record Prompt
{
    public required int Player { get; init; }
}

/// <summary>Pick the cards of the starting hand to replace.</summary>
public sealed record MulliganPrompt(IReadOnlyList<CardInfo> Cards, IReadOnlyList<int> CardIds) : Prompt;

/// <summary>Discover, Adapt: pick one of the options.</summary>
/// <param name="SourceName">The card the choice comes from.</param>
public sealed record ChoicePrompt(ChoiceKind Kind, IReadOnlyList<CardInfo> Options, string SourceName) : Prompt;

/// <summary>What the session tells its viewers.</summary>
public abstract record SessionUpdate
{
    /// <summary>The state after the update, one view per player (index = viewer).</summary>
    public required IReadOnlyList<GameView> Views { get; init; }
}

/// <summary>
/// Things happened. <see cref="Names"/> has the name of every entity the events mention,
/// taken when they happened (a minion that died is gone from the views).
/// </summary>
public sealed record EventsUpdate(IReadOnlyList<GameEvent> Events, IReadOnlyDictionary<int, string> Names) : SessionUpdate
{
    /// <summary>
    /// For each player, the ids of cards they mustn't learn about: cards in the other
    /// player's hand, deck and secrets when the update was made. Used by
    /// <see cref="Visibility.ForPlayer"/>; never sent anywhere.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<IReadOnlySet<int>> HiddenFrom { get; init; } = Array.Empty<IReadOnlySet<int>>();

    /// <summary>
    /// The table as it goes: for each event (same index), the characters whose stats changed by
    /// then, or null if none did. Lets the client show health dropping on the hit and buffs as
    /// they come, instead of only the final <see cref="SessionUpdate.Views"/>.
    /// </summary>
    public IReadOnlyList<BoardStats?> Stats { get; init; } = Array.Empty<BoardStats?>();
}

/// <summary>A character's visible state at one moment (all public: the board is open).</summary>
/// <param name="Keywords">For a minion, all its keywords now (Taunt, Stealth, Poisonous...); for a hero, none.</param>
public sealed record CharacterStats(int Id, int Attack, int Health, int MaxHealth, int Armor, bool DivineShield, bool Frozen)
{
    public Cards.Keyword Keywords { get; init; }

    public bool Silenced { get; init; }

    public bool Immune { get; init; }

    public bool Stealth { get; init; }

    public bool HasDeathrattle { get; init; }

    public bool HasTrigger { get; init; }
}

/// <summary>A player's weapon at one moment.</summary>
public sealed record WeaponStats(int Player, int Id, int Attack, int Durability);

/// <summary>A card in hand at one moment: its cost right now and its stats with buffs from hand.</summary>
public sealed record HandCardStats(int Id, int Cost, int Attack, int Health);

/// <summary>What changed at one event: characters, weapons, cards in hand.</summary>
public sealed record BoardStats(IReadOnlyList<CharacterStats> Characters)
{
    public IReadOnlyList<WeaponStats> Weapons { get; init; } = Array.Empty<WeaponStats>();

    /// <summary>Cards in hand whose cost or stats changed; only the viewer's own (see <see cref="Visibility"/>).</summary>
    public IReadOnlyList<HandCardStats> Hand { get; init; } = Array.Empty<HandCardStats>();
}

/// <summary>The game waits for a player's decision.</summary>
public sealed record PromptUpdate(Prompt Prompt) : SessionUpdate
{
    /// <summary>Other decisions open at the same time (the mulligan: both players choose at once).</summary>
    public IReadOnlyList<Prompt> Others { get; init; } = Array.Empty<Prompt>();

    /// <summary><see cref="Prompt"/> and <see cref="Others"/>.</summary>
    [JsonIgnore]
    public IEnumerable<Prompt> All => Others.Prepend(Prompt);
}

/// <summary>A command was refused; nothing changed.</summary>
public sealed record CommandFailed(int Player, string Error) : SessionUpdate;

/// <summary>The engine crashed on a command. The game can't go on.</summary>
public sealed record SessionCrashed(string Error) : SessionUpdate;
