using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Cards;

/// <summary>
/// A temporary change to the cost of a player's next matching card. Used up when such a card is
/// played (unless <see cref="Uses"/> is null); with <see cref="Turn"/> it only lasts that turn.
/// </summary>
public sealed class CostEffect
{
    public Filter? Where { get; init; }

    public int Amount { get; init; }

    public int? SetTo { get; init; }

    /// <summary>How many cards it applies to; null means every matching card.</summary>
    public int? Uses { get; set; } = 1;

    /// <summary>The turn number it lasts until (inclusive); null means until used.</summary>
    public int? Turn { get; init; }

    /// <summary>The turn it starts on (Millhouse Manastorm: the opponent's next turn).</summary>
    public int FromTurn { get; init; }
}
