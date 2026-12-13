using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public sealed class TwigOfTheWorldTreeTests
{
    private static readonly string[] Formats =
    {
        "standard-2017-12", "wild-2017-12", "standard-2018-03",
        "standard-witchwood-release", "standard-witchwood-final",
        "standard-boomsday-release", "standard-boomsday-final",
        "standard-rastakhan-release", "standard-rastakhan-final",
    };

    private static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, id =>
    {
        using var data = typeof(TwigOfTheWorldTreeTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.ManaCrystalData.json")!;
        var format = GameFormat.Get(id);
        var converted = HearthstoneJsonConverter.Convert(new StreamReader(data).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("mana-crystals.json", converted.Json)).Database);
    });

    public static IEnumerable<object[]> Snapshots => Formats.Select(id => new object[] { id });
    public static IEnumerable<object[]> Breaks =>
        from id in Formats
        from maxMana in new[] { 5, 10 }
        from cause in new[] { "attack", "replacement", "ooze" }
        select new object[] { id, maxMana, cause };

    private static Game Start(string id) => TestGame.Start(cards: Databases[id], format: GameFormat.Get(id));

    [Theory, MemberData(nameof(Breaks))]
    public void Breaking_Twig_grants_ten_available_mana_even_at_the_crystal_cap(string id, int maxMana, string cause)
    {
        var game = Start(id); var owner = game.P1(); var opponent = game.P2();
        var twig = game.EquipWeapon(owner, game.Cards.Get("LOOT_392"));
        if (cause == "ooze") game.EndTurn().AssertOk();
        owner.SetMana(maxMana); owner.Mana = 0;
        switch (cause)
        {
            case "attack":
                twig.Durability = 1;
                game.Attack(owner.Hero.Id, opponent.Hero.Id).AssertOk();
                Assert.Null(owner.Weapon);
                break;
            case "replacement":
                var replacement = game.Give(owner, TestCards.Greataxe);
                owner.Mana = game.GetCost(replacement);
                game.PlayCard(replacement.Id).AssertOk();
                Assert.Equal(replacement.Id, owner.Weapon!.Id);
                break;
            case "ooze":
                opponent.SetMana(2);
                var ooze = game.Give(opponent, game.Cards.Get("EX1_066"));
                game.PlayCard(ooze.Id).AssertOk();
                Assert.Null(owner.Weapon);
                Assert.Equal(0, opponent.Mana);
                break;
        }
        Assert.Equal(10, owner.MaxMana); Assert.Equal(10, owner.Mana);
        Assert.Contains(game.Log, e => e is ManaGained m && m.PlayerIndex == owner.Index && m.Amount > 0);
        var view = GameView.Build(game, owner.Index);
        Assert.Equal(10, view.Me.MaxMana); Assert.Equal(10, view.Me.Mana);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Removing_Twig_without_destroying_it_does_not_trigger_its_deathrattle(string id)
    {
        var game = Start(id); var owner = game.P1();
        game.EquipWeapon(owner, game.Cards.Get("LOOT_392"));
        owner.SetMana(5); owner.Mana = 0;
        game.RemoveWeapon(owner); game.Settle();
        Assert.Null(owner.Weapon); Assert.Equal(5, owner.MaxMana); Assert.Equal(0, owner.Mana);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Nourish_gives_two_available_mana_even_when_fewer_new_crystals_fit(string id)
    {
        foreach (var maxMana in new[] { 9, 10 })
        {
            var game = Start(id); var player = game.P1(); player.SetMana(maxMana);
            var card = game.Give(player, game.Cards.Get("EX1_164"));
            game.PlayCard(card.Id, option: 0).AssertOk();
            Assert.Equal(10, player.MaxMana); Assert.Equal(maxMana - 5 + 2, player.Mana);
        }
    }

    [Theory]
    [InlineData("standard-boomsday-release")]
    [InlineData("standard-boomsday-final")]
    public void Biology_Project_grants_available_mana_to_both_players_at_ten_crystals(string id)
    {
        var game = Start(id); game.P1().SetMana(10); game.P2().SetMana(10); game.P2().Mana = 0;
        var card = game.Give(game.P1(), game.Cards.Get("BOT_054"));
        game.PlayCard(card.Id).AssertOk();
        Assert.Equal(10, game.P1().MaxMana); Assert.Equal(10, game.P1().Mana);
        Assert.Equal(10, game.P2().MaxMana); Assert.Equal(2, game.P2().Mana);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    public void Empty_crystals_do_not_restore_spent_mana(int maxMana)
    {
        var game = Start("standard-boomsday-release"); var player = game.P1();
        player.SetMana(maxMana); player.Mana = 3;
        game.GainManaCrystals(player, 2, empty: true);
        Assert.Equal(10, player.MaxMana); Assert.Equal(3, player.Mana);
    }
}
