using System.Text.Json;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using static BrewStone.Engine.Tests.BoomsdayCompletionFixture;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayPlayableTests
{
    public static IEnumerable<object[]> Snapshots => Formats.Select(f => new object[] { f });

    [Theory, MemberData(nameof(Snapshots))]
    public void Opened_snapshots_are_in_the_menu_with_their_own_build_and_readiness_requirements(string id)
    {
        var format = GameFormat.Get(id);
        Assert.False(format.IsInDevelopment); Assert.Contains(format, GameFormat.BuiltIn);
        Assert.DoesNotContain(format, GameFormat.InDevelopment); Assert.False(format.IsDefault);
        Assert.Equal("BOOMSDAY", format.RequiredCardSet); Assert.Equal(135, format.RequiredCollectibleCards);
        Assert.Equal(1044, format.RequiredDeckableCards); Assert.Equal(1043, format.RequiredImplementedCards);
        var cards = Databases[id];
        Assert.Equal(id.EndsWith("release") ? 5 : 7, cards.Get("BOT_270").Cost);
        Assert.Equal(id.EndsWith("release") ? 1 : 2, cards.Get("NEW1_012").Cost);
        foreach (var key in DeckSource.BoomsdayRecipes.Keys)
        {
            var (deck, errors) = new DeckSource(key).TryBuild(cards, key, format, 0);
            Assert.Empty(errors); Assert.Equal(30, deck!.Deck.Count);
            Assert.NotEmpty(new DeckSource(key).TryBuild(cards, key, GameFormat.Get("standard-witchwood-release"), 0).Problems);
        }
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Partial_or_mislabeled_expansion_data_is_rejected_before_starting_a_match(string id)
    {
        var format = GameFormat.Get(id);
        // The offline fixture is intentionally a subset of Standard. Test the expansion gate independently.
        var setOnly = format with { RequiredDeckableCards = 0, RequiredImplementedCards = 0 };
        FormatCardData.Validate(Databases[id], setOnly);
        Assert.Throws<InvalidDataException>(() => FormatCardData.Validate(Databases[id], format));
        using var stream = typeof(BoomsdayPlayableTests).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        using var doc = JsonDocument.Parse(new StreamReader(stream).ReadToEnd());
        var partial = JsonSerializer.Serialize(doc.RootElement.EnumerateArray().Where(c => c.GetProperty("id").GetString() != "BOT_107"));
        var converted = HearthstoneJsonConverter.Convert(partial, build: format.Build!);
        var cards = CardDatabase.ForFormat(format).WithCardData(("partial.json", converted.Json)).Database;
        Assert.Throws<InvalidDataException>(() => FormatCardData.Validate(cards, setOnly));
        var wrong = setOnly with { Build = id.EndsWith("release") ? "27358" : "25770" };
        Assert.Throws<InvalidDataException>(() => FormatCardData.Validate(Databases[id], wrong));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Class_discover_has_the_historical_fourfold_weight_while_deck_options_stay_unweighted(string id)
    {
        var own = TestCards.Brute with { Id = "D_OWN", Class = CardClass.Mage };
        var a = TestCards.Brute with { Id = "D_A", Class = CardClass.Neutral };
        var b = TestCards.Brute with { Id = "D_B", Class = CardClass.Neutral };
        var pool = new[] { own, a, b }; var weighted = 0; var uniform = 0;
        for (ulong seed = 0; seed < 400; seed++)
        {
            var g = Start(id, seed);
            var offered = g.DiscoverOptions(pool, 3, CardClass.Mage);
            Assert.Equal(3, offered.Distinct().Count());
            if (offered[0] == own) weighted++;
            var other = Start(id, seed);
            Assert.Equal(offered, other.DiscoverOptions(pool, 3, CardClass.Mage));
            if (Start(id, seed).DiscoverOptions(pool, 3)[0] == own) uniform++;
        }
        Assert.InRange(weighted, 235, 300); Assert.InRange(uniform, 100, 170);
    }
}
