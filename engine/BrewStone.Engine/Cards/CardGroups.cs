namespace BrewStone.Engine.Cards;

/// <summary>
/// Card groups that set mechanics use. The groups themselves (which ids) are in the card data
/// files ("groups"), so another format or set can bring its own.
/// </summary>
public static class CardGroups
{
    /// <summary>C'Thun: buffs to it apply wherever it is (Whispers of the Old Gods).</summary>
    public const string Cthun = "cthun";

    /// <summary>The Jade Golem tokens, 1/1 first (Mean Streets of Gadgetzan).</summary>
    public const string JadeGolems = "jadeGolems";

    /// <summary>The options Adapt picks from (Journey to Un'Goro).</summary>
    public const string Adaptations = "adaptations";
}
