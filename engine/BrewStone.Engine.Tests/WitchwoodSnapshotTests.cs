using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public sealed class WitchwoodSnapshotTests
{
    private static CardDatabase Load(string id)
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(WitchwoodSnapshotTests).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.WitchwoodBalance{format.Build}.json")!;
        var converted = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("balance.json", converted.Json)).Database);
    }

    [Fact]
    public void Final_snapshot_is_available_with_its_own_build_and_complete_data_gate()
    {
        var final = GameFormat.Get("standard-witchwood-final");
        Assert.Contains(final, GameFormat.BuiltIn); Assert.False(final.IsInDevelopment);
        Assert.Equal("24589", final.Build); Assert.Equal("11.1.1.24589", final.Patch);
        Assert.Equal("GILNEAS", final.RequiredCardSet); Assert.Equal(135, final.RequiredCollectibleCards);
        Assert.Equal(909, final.RequiredDeckableCards); Assert.Equal(908, final.RequiredImplementedCards);
        Assert.Throws<InvalidDataException>(() => FormatCardData.Validate(Load(final.Id), final));
    }

    [Theory]
    [InlineData("standard-witchwood-release", 5, 6, 5, 4, 5, 8)]
    [InlineData("standard-witchwood-final", 8, 7, 6, 5, 4, 4)]
    public void Actual_cards_use_their_snapshot_balance(string id, int naga, int summoner, int lackey, int call, int coreStats, int healing)
    {
        var cards = Load(id);
        Assert.Equal(naga, cards.Get("LOE_038").Cost);
        Assert.Equal(summoner, cards.Get("LOOT_539").Cost);
        Assert.Equal(lackey, cards.Get("LOOT_306").Cost);
        Assert.Equal(call, cards.Get("LOOT_093").Cost);

        var game = TestGame.Start(cards: cards, format: GameFormat.Get(id));
        var minion = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.Play(cards.Get("UNG_067t1")).AssertOk();
        Assert.Equal(coreStats, minion.Attack); Assert.Equal(coreStats, minion.Health);
        var later = game.PutOnBoard(game.P1(), TestCards.Mote);
        Assert.Equal(coreStats, later.Attack); Assert.Equal(coreStats, later.Health);

        game = TestGame.Start(cards: cards, format: GameFormat.Get(id));
        var victim = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.DealDamage(null, game.P1().Hero, 12);
        game.Play(cards.Get("LOOT_017"), victim).AssertOk();
        Assert.Empty(game.P1().Board); Assert.Equal(18 + healing, game.P1().Hero.Health);
    }
}
