using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class RastakhanFormatTests
{
    [Theory]
    [InlineData("standard-rastakhan-release", "13.0.0.27845", "27845", "2018-11-29")]
    [InlineData("standard-rastakhan-final", "13.2.0.28855", "28855", "2019-02-05")]
    public void Playable_snapshots_extend_boomsday(string id, string patch, string build, string date)
    {
        var previous = GameFormat.Get("standard-boomsday-final");
        var format = GameFormat.Get(id);
        Assert.False(format.IsInDevelopment);
        Assert.False(format.IsDefault);
        Assert.DoesNotContain(format, GameFormat.InDevelopment);
        Assert.Contains(format, GameFormat.BuiltIn);
        Assert.Equal(Version.Parse(patch), format.Rules.Patch);
        Assert.Equal((patch, build, date), (format.Patch, format.Build, format.Date));
        Assert.Equal(previous.Sets.Append("TROLL"), format.Sets);
        Assert.Equal(previous.Banned, format.Banned);
        Assert.Equal("TROLL", format.RequiredCardSet);
        Assert.Equal(135, format.RequiredCollectibleCards);
        Assert.Equal(1183, format.RequiredDeckableCards);
        Assert.Equal(1181, format.RequiredImplementedCards);

        // A choice and its separate transform target are both MINION in the 13.x data.
        var data = HearthstoneJsonConverter.Convert("""
            [
              {"id":"GIL_188a","name":"Choice","type":"MINION","attack":4,"health":2,"cost":3},
              {"id":"GIL_188t","name":"Form","type":"MINION","attack":4,"health":2,"cost":3}
            ]
            """, build: build);
        var cards = CardDatabase.ForFormat(format).WithCardData(("forms.json", data.Json)).Database;
        var choice = cards.Get("GIL_188a");
        Assert.Equal(CardType.Spell, choice.Type);
        Assert.IsType<TransformEffect>(Assert.Single(choice.OnPlay));
        Assert.False(choice.IsVanilla);
        Assert.Equal(CardType.Minion, cards.Get("GIL_188t").Type);
        Assert.Throws<CardDataException>(() => CardDatabase.ForFormat(previous).WithCardData(("forms.json", data.Json)));
    }
}
