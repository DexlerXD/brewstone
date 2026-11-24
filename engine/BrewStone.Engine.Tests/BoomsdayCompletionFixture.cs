using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

internal static class BoomsdayCompletionFixture
{
    internal static readonly string[] Formats = { "standard-boomsday-release", "standard-boomsday-final" };
    internal static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, id =>
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(BoomsdayCompletionFixture).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        var (cards, report) = CardDatabase.ForFormat(format).WithCardData(("completion-fixture.json", data.Json));
        Assert.DoesNotContain(report.Broken, c => c.Card.Set == "BOOMSDAY");
        return TestCards.On(cards).With(("completion-tests.json", """
        {"set":"CORE","cards":[
          {"id":"C_BUFF","name":"Buff","type":"spell","cost":1,"target":"friendlyMinion","effects":[{"do":"buff","attack":1,"health":2}]},
          {"id":"C_HIT","name":"Hit","type":"spell","cost":1,"target":"anyMinion","effects":[{"do":"damage","amount":1}]},
          {"id":"C_DRAW","name":"Draw","type":"spell","cost":1,"effects":[{"do":"draw","count":2}]},
          {"id":"C_BACKSTAB","name":"Backstab","type":"spell","cost":0,"target":{"type":"anyMinion","where":{"damaged":false}},"effects":[{"do":"damage","amount":2}]},
          {"id":"C_OVERLOAD","name":"Overload","type":"spell","cost":1,"overload":2,"effects":[{"do":"gainArmor","amount":1}]},
          {"id":"C_ARMOR","name":"Armor","type":"minion","cost":1,"attack":1,"health":2,"deathrattle":[{"do":"gainArmor","amount":1}]},
          {"id":"C_BATTLECRY","name":"Battlecry","type":"minion","cost":3,"attack":2,"health":3,"battlecry":[{"do":"gainArmor","amount":5}]},
          {"id":"C_DRAW_FLOOP","name":"Draw Floop","type":"minion","cost":1,"attack":1,"health":2,"battlecry":[{"do":"addToHand","card":"BOT_434"}]},
          {"id":"C_RUSH_WATCH","name":"Rush Watch","type":"minion","cost":1,"attack":1,"health":10,"triggers":[{"on":"minionSummoned","scope":"otherFriendlyMinion","where":{"keywords":["rush"]},"effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"C_FIVE_WATCH","name":"Five Watch","type":"minion","cost":1,"attack":1,"health":10,"triggers":[{"on":"summoned","scope":"otherFriendlyMinion","where":{"attack":5},"effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"C_ATTACK_WATCH","name":"Attacker","type":"minion","cost":1,"attack":1,"health":20,"keywords":["cantAttack"],"triggers":[{"on":"afterAttack","scope":"self","effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"C_LARGE_DEATH","name":"Large Death","type":"minion","cost":1,"attack":1,"health":20,"deathrattle":[{"do":"summon","card":"T_MOTE","count":7}]}
        ]}
        """));
    });
    internal static Game Start(string format, ulong seed = 1) => TestGame.Start(cards: Databases[format], format: GameFormat.Get(format), seed: seed);
    internal static CardDefinition C(this Game g, string id) => g.Cards.Get(id);
    internal static Minion Board(this Game g, string id, Player? player = null) => g.PutOnBoard(player ?? g.P1(), g.C(id));
    internal static void Cast(this Game g, string id, Character? target = null) => g.Play(g.C(id), target).AssertOk();
    internal static void Kill(this Game g, Minion minion) { g.Destroy(minion); g.Settle(); }
}
