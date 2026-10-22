using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

// Hotseat text client: both players share one terminal.
// Usage: dotnet run --project engine/BrewStone.Cli [-- --seed 123]

var seed = (ulong)Random.Shared.NextInt64();
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--seed" && ulong.TryParse(args[i + 1], out var parsed))
        seed = parsed;
}

var game = new Game(new GameSetup
{
    First = StarterDecks.Mage("Player 1"),
    Second = StarterDecks.Warlock("Player 2"),
    Seed = seed,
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
    Console.WriteLine($"You:   {HeroLine(me)} | Deck {me.Deck.Count} | Hero Power: {me.HeroPower.Name} ({power})");
    Console.WriteLine("  Hand:");
    foreach (var card in me.Hand)
    {
        var playable = game.CanPlayCard(card.Id) ? "*" : " ";
        var stats = card.Definition.Type == CardType.Minion
            ? $" {card.Definition.Attack}/{card.Definition.Health}"
            : "";
        var text = string.IsNullOrEmpty(card.Definition.Text) ? "" : $" — {card.Definition.Text}";
        Console.WriteLine($"   {playable} #{card.Id,-3} {card.Definition.Name} ({card.Cost}){stats}{text}");
    }
}

static string HeroLine(Player player) =>
    $"{player.Hero.Name} [#{player.Hero.Id}] {player.Hero.Health} hp | Mana {player.Mana}/{player.MaxMana}";

static string BoardLine(Player player, bool showReady)
{
    if (player.Board.Count == 0)
        return "(empty)";

    return string.Join("  ", player.Board.Select(m =>
    {
        var flags = m.HasTaunt ? " Taunt" : "";
        var ready = showReady && m.CanAttack ? "*" : "";
        return $"[#{m.Id} {m.Name} {m.Attack}/{m.Health}{flags}]{ready}";
    }));
}

static string Name(Game game, int id) => game.GetEntity(id) switch
{
    Character c => c.Name,
    Card c => c.Definition.Name,
    _ => $"#{id}",
};

static string? Describe(Game game, GameEvent e)
{
    string P(int index) => game.Players[index].Name;

    return e switch
    {
        TurnStarted t => $"{P(t.PlayerIndex)} starts turn {t.Turn}.",
        CardDrawn d => $"{P(d.PlayerIndex)} draws a card.",
        CardBurned b => $"{P(b.PlayerIndex)}'s hand is full: {CardDatabase.Get(b.CardDefinitionId).Name} is destroyed.",
        CardDiscarded d => $"{P(d.PlayerIndex)} discards {CardDatabase.Get(d.CardDefinitionId).Name}.",
        FatigueDamage f => $"{P(f.PlayerIndex)} is out of cards! Fatigue {f.Amount}.",
        CardPlayed c => $"{P(c.PlayerIndex)} plays {CardDatabase.Get(c.CardDefinitionId).Name}"
                        + (c.TargetId is { } t ? $" targeting {Name(game, t)}." : "."),
        HeroPowerUsed h => $"{P(h.PlayerIndex)} uses {CardDatabase.Get(h.CardDefinitionId).Name}"
                           + (h.TargetId is { } t ? $" on {Name(game, t)}." : "."),
        AttackDeclared a => $"{Name(game, a.AttackerId)} attacks {Name(game, a.DefenderId)}.",
        DamageDealt d => $"{Name(game, d.TargetId)} takes {d.Amount} damage.",
        MinionDied m => $"{CardDatabase.Get(m.CardDefinitionId).Name} dies.",
        ManaGained m => $"{P(m.PlayerIndex)} gains {m.Amount} mana.",
        _ => null,
    };
}

partial class Program
{
    private const string Help =
        "Commands: play <card#> [target#] [position] | attack <attacker#> <target#> | power [target#] | end | quit. "
        + "Cards marked * are playable; minions marked * can attack.";
}
