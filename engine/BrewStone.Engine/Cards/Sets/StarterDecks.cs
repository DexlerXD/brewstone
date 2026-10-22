namespace BrewStone.Engine.Cards.Sets;

/// <summary>Ready-made decks for quick test games.</summary>
public static class StarterDecks
{
    public static PlayerSetup Mage(string playerName = "Mage") => new()
    {
        Name = playerName,
        HeroName = "Jaina Proudmoore",
        HeroPower = BasicCards.Fireblast,
        Deck = TwoOfEach(
            BasicCards.Wisp,
            BasicCards.ArcaneMissiles,
            BasicCards.MurlocRaider,
            BasicCards.ElvenArcher,
            BasicCards.StonetuskBoar,
            BasicCards.ArcaneExplosion,
            BasicCards.BloodfenRaptor,
            BasicCards.RiverCrocolisk,
            BasicCards.BluegillWarrior,
            BasicCards.FrostwolfGrunt,
            BasicCards.ArcaneIntellect,
            BasicCards.IronfurGrizzly,
            BasicCards.Fireball,
            BasicCards.ChillwindYeti,
            BasicCards.BoulderfistOgre),
    };

    public static PlayerSetup Warlock(string playerName = "Warlock") => new()
    {
        Name = playerName,
        HeroName = "Gul'dan",
        HeroPower = BasicCards.LifeTap,
        Deck = TwoOfEach(
            BasicCards.Wisp,
            BasicCards.MortalCoil,
            BasicCards.Voidwalker,
            BasicCards.MurlocRaider,
            BasicCards.ElvenArcher,
            BasicCards.StonetuskBoar,
            BasicCards.Succubus,
            BasicCards.BloodfenRaptor,
            BasicCards.RiverCrocolisk,
            BasicCards.BluegillWarrior,
            BasicCards.FrostwolfGrunt,
            BasicCards.IronfurGrizzly,
            BasicCards.Hellfire,
            BasicCards.ChillwindYeti,
            BasicCards.BoulderfistOgre),
    };

    private static IReadOnlyList<CardDefinition> TwoOfEach(params CardDefinition[] cards) =>
        cards.SelectMany(c => new[] { c, c }).ToList();
}
