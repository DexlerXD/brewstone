using BrewStone.Engine;
using BrewStone.Engine.Entities;

namespace BrewStone.Cli;

/// <summary>Asks the mulligan and Discover/Adapt choices in the terminal (hotseat).</summary>
internal sealed class ConsoleChoices : IPlayerChoices
{
    public IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Mulligan: {player.Name} ===");
        for (var i = 0; i < startingHand.Count; i++)
        {
            var card = startingHand[i].Definition;
            Console.WriteLine($"   {i + 1}) {card.Name} ({card.Cost}) — {card.Text}");
        }

        Console.Write("Numbers of the cards to replace (e.g. \"1 3\"), empty to keep all: ");
        var line = Console.ReadLine() ?? "";
        return line.Split(' ', ',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.TryParse(part, out var n) ? n : 0)
            .Where(n => n >= 1 && n <= startingHand.Count)
            .Select(n => startingHand[n - 1].Id)
            .Distinct()
            .ToList();
    }

    public int Choose(Game game, Player player, ChoiceRequest request)
    {
        Console.WriteLine($"  {player.Name}, {request.Kind}:");
        for (var i = 0; i < request.Options.Count; i++)
        {
            var card = request.Options[i];
            Console.WriteLine($"   {i + 1}) {card.Name} ({card.Cost}) — {card.Text}");
        }

        return (AskNumber(request.Options.Count) ?? 1) - 1;
    }

    /// <summary>Reads a number from 1 to max; null if input ends.</summary>
    public static int? AskNumber(int max)
    {
        while (true)
        {
            Console.Write($"Pick 1-{max}: ");
            var line = Console.ReadLine();
            if (line is null)
                return null;
            if (int.TryParse(line.Trim(), out var n) && n >= 1 && n <= max)
                return n;
        }
    }
}
