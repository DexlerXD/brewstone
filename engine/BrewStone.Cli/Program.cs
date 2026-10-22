using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

// Hotseat text client: both players share one terminal.
// Usage: dotnet run --project engine/BrewStone.Cli -- [--seed 123] [--p1 mage] [--p2 warrior] [--cards ./my-cards]

var seed = (ulong)Random.Shared.NextInt64();
var deck1 = "mage";
var deck2 = "warlock";
var cards = CardDatabase.Default;

for (var i = 0; i < args.Length - 1; i++)
{
    switch (args[i])
    {
        case "--seed" when ulong.TryParse(args[i + 1], out var parsed):
            seed = parsed;
            break;
        case "--p1":
            deck1 = args[i + 1];
            break;
        case "--p2":
            deck2 = args[i + 1];
            break;
        case "--cards":
            try
            {
                cards = cards.WithDirectory(args[i + 1]);
                Console.WriteLine($"Loaded custom cards from {args[i + 1]} ({cards.Count} cards total).");
            }
            catch (CardDataException e)
            {
                Console.WriteLine(e.Message);
                return;
            }
            break;
    }
}

var game = new Game(new GameSetup
{
    First = Deck(deck1, "Player 1"),
    Second = Deck(deck2, "Player 2"),
    Seed = seed,
    Cards = cards,
});

game.EventRaised += e =>
{
    var text = Describe(game, e);
    if (text is not null)
        Console.WriteLine($"  > {text}");
};

Console.WriteLine($"BrewStone CLI — seed {seed}. Type 'help' for commands.");
game.Start();

while (game.Phase == GamePhase.Playing)
{
    PrintState(game);
    Console.Write($"{game.CurrentPlayer.Name}> ");
    var line = Console.ReadLine();
    if (line is null)
        break;

    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0)
        continue;

    int? Arg(int index) => parts.Length > index && int.TryParse(parts[index], out var v) ? v : null;

    ActionResult? result = parts[0].ToLowerInvariant() switch
    {
        "play" or "p" when Arg(1) is { } id => game.PlayCard(id, Arg(2), Arg(3)),
        "attack" or "a" when Arg(1) is { } attacker && Arg(2) is { } defender => game.Attack(attacker, defender),
        "power" or "hp" => game.UseHeroPower(Arg(1)),
        "end" or "e" => game.EndTurn(),
        "quit" or "q" => null,
        _ => ActionResult.Fail(Help),
    };

    if (result is null)
        return;
    if (!result.Value.Success)
        Console.WriteLine($"  ! {result.Value.Error}");
}

if (game.Phase == GamePhase.Over)
{
    Console.WriteLine(game.Winner is null
        ? "The game is a draw!"
        : $"{game.Winner.Name} wins!");
}

return;

PlayerSetup Deck(string name, string playerName) => name.ToLowerInvariant() switch
{
    "mage" => StarterDecks.Mage(playerName, cards),
    "warlock" => StarterDecks.Warlock(playerName, cards),
    "warrior" => StarterDecks.Warrior(playerName, cards),
    _ => throw new ArgumentException($"Unknown deck '{name}'. Available: mage, warlock, warrior."),
};

static void PrintState(Game game)
{
    var me = game.CurrentPlayer;
    var enemy = me.Opponent;

    Console.WriteLine();
    Console.WriteLine($"=== Turn {game.Turn}: {me.Name} ===");
    Console.WriteLine($"Enemy: {HeroLine(enemy)} | Hand {enemy.Hand.Count} | Deck {enemy.Deck.Count}");
    Console.WriteLine($"  Enemy board: {BoardLine(enemy, showReady: false)}");
    Console.WriteLine($"  Your board:  {BoardLine(me, showReady: true)}");
    var power = me.HeroPowerUsedThisTurn ? "used" : $"{me.HeroPower.Cost} mana";
    var heroReady = me.Hero.CanAttack ? " | hero can attack*" : "";
    Console.WriteLine($"You:   {HeroLine(me)} | Deck {me.Deck.Count} | Hero Power: {me.HeroPower.Name} ({power}){heroReady}");
    Console.WriteLine("  Hand:");
    foreach (var card in me.Hand)
    {
        var definition = card.Definition;
        var playable = game.CanPlayCard(card.Id) ? "*" : " ";
        var stats = definition.Type switch
        {
            CardType.Minion => $" {definition.Attack}/{definition.Health}",
            CardType.Weapon => $" {definition.Attack}/{definition.Durability} weapon",
            _ => "",
        };
        var text = string.IsNullOrEmpty(definition.Text) ? "" : $" — {definition.Text}";
        Console.WriteLine($"   {playable} #{card.Id,-3} {definition.Name} ({card.Cost}){stats}{text}");
    }
}

static string HeroLine(Player player)
{
    var hero = player.Hero;
    var armor = hero.Armor > 0 ? $" +{hero.Armor} armor" : "";
    var weapon = player.Weapon is { } w ? $" | {w.Name} {w.Attack}/{w.Durability}" : "";
    var frozen = hero.IsFrozen ? " (frozen)" : "";
    return $"{hero.Name} [#{hero.Id}] {hero.Health} hp{armor}{frozen}{weapon} | Mana {player.Mana}/{player.MaxMana}";
}

static string BoardLine(Player player, bool showReady)
{
    if (player.Board.Count == 0)
        return "(empty)";

    return string.Join("  ", player.Board.Select(m =>
    {
        var flags = new List<string>();
        foreach (var keyword in Enum.GetValues<Keyword>())
        {
            if (keyword != Keyword.None && m.HasKeyword(keyword))
                flags.Add(keyword.ToString());
        }
        if (m.IsFrozen)
            flags.Add("frozen");
        if (m.IsSilenced)
            flags.Add("silenced");

        var flagText = flags.Count > 0 ? " " + string.Join(",", flags) : "";
        var ready = showReady && m.CanAttack ? "*" : "";
        return $"[#{m.Id} {m.Name} {m.Attack}/{m.Health}{flagText}]{ready}";
    }));
}

static string Name(Game game, int id) => game.GetEntity(id) switch
{
    Character c => c.Name,
    Card c => c.Definition.Name,
    Weapon w => w.Name,
    _ => $"#{id}",
};

static string? Describe(Game game, GameEvent e)
{
    string P(int index) => game.Players[index].Name;
    string C(string id) => game.Cards.Get(id).Name;

    return e switch
    {
        TurnStarted t => $"{P(t.PlayerIndex)} starts turn {t.Turn}.",
        CardDrawn d => $"{P(d.PlayerIndex)} draws a card.",
        CardBurned b => $"{P(b.PlayerIndex)}'s hand is full: {C(b.CardDefinitionId)} is destroyed.",
        CardDiscarded d => $"{P(d.PlayerIndex)} discards {C(d.CardDefinitionId)}.",
        CardAddedToHand a when game.Turn > 0 => $"{P(a.PlayerIndex)} gets {C(a.CardDefinitionId)}.",
        FatigueDamage f => $"{P(f.PlayerIndex)} is out of cards! Fatigue {f.Amount}.",
        CardPlayed c => $"{P(c.PlayerIndex)} plays {C(c.CardDefinitionId)}"
                        + (c.TargetId is { } t ? $" targeting {Name(game, t)}." : "."),
        HeroPowerUsed h => $"{P(h.PlayerIndex)} uses {C(h.CardDefinitionId)}"
                           + (h.TargetId is { } t ? $" on {Name(game, t)}." : "."),
        MinionSummoned s => $"{C(s.CardDefinitionId)} is summoned for {P(s.PlayerIndex)}.",
        AttackDeclared a => $"{Name(game, a.AttackerId)} attacks {Name(game, a.DefenderId)}.",
        DamageDealt d => $"{Name(game, d.TargetId)} takes {d.Amount} damage.",
        Healed h => $"{Name(game, h.TargetId)} is healed for {h.Amount}.",
        ArmorGained a => $"{P(a.PlayerIndex)} gains {a.Amount} armor.",
        DivineShieldLost d => $"{Name(game, d.MinionId)} loses Divine Shield.",
        StealthLost s => $"{Name(game, s.MinionId)} is revealed.",
        CharacterFrozen f => $"{Name(game, f.CharacterId)} is frozen.",
        CharacterThawed t => $"{Name(game, t.CharacterId)} thaws.",
        MinionSilenced s => $"{Name(game, s.MinionId)} is silenced.",
        CharacterBuffed b => $"{Name(game, b.CharacterId)} gets +{b.Attack}/+{b.Health}{(b.ThisTurn ? " this turn" : "")}.",
        KeywordsGained k => $"{Name(game, k.MinionId)} gains {k.Keywords}.",
        EffectTriggered t => $"{Name(game, t.SourceId)}: {t.Kind}.",
        MinionDied m => $"{C(m.CardDefinitionId)} dies.",
        ManaGained m => $"{P(m.PlayerIndex)} gains {m.Amount} mana.",
        WeaponEquipped w => $"{P(w.PlayerIndex)} equips {C(w.CardDefinitionId)}.",
        WeaponDestroyed w => $"{P(w.PlayerIndex)}'s {C(w.CardDefinitionId)} breaks.",
        _ => null,
    };
}

partial class Program
{
    private const string Help =
        "Commands: play <card#> [target#] [position] | attack <attacker#> <target#> | power [target#] | end | quit. "
        + "Cards marked * are playable; minions marked * can attack. Attack with your hero using its #.";
}
