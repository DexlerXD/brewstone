using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Cli;

/// <summary>
/// Hotseat text game: both players share one terminal.
/// Options: --seed N, --p1/--p2 (mage | warlock | warrior | random-&lt;class&gt; | a deck code),
/// --cards DIR (custom cards), --data FILE|DIR (card data), --format ID (check decks).
/// </summary>
internal static class PlayCommand
{
    private const string Help =
        "Commands: play <card#> [target#] [position] | attack <attacker#> <target#> | power [target#] | end | quit. "
        + "Cards marked * are playable; minions marked * can attack. Attack with your hero using its #.";

    public static int Run(Options options)
    {
        var seed = options.Get("seed") is { } seedText ? ulong.Parse(seedText) : (ulong)Random.Shared.NextInt64();
        var (cards, _) = options.LoadCards();
        if (!cards.HasCardData)
        {
            Console.WriteLine("Card data isn't loaded. Import it once and pass it with --data:");
            Console.WriteLine("  import --build 22611 --lang ruRU");
            Console.WriteLine("  play --data cards-cache/hsjson-22611-ruRU.json");
            return 1;
        }

        var format = options.Format;
        if (format?.IsInDevelopment == true)
            Console.WriteLine($"In development: {format.Name}. Card coverage and mechanics are incomplete.");

        var first = Deck(options.Get("p1", "mage"), "Player 1", cards, format, seed);
        var second = Deck(options.Get("p2", "warlock"), "Player 2", cards, format, seed + 1);

        foreach (var setup in new[] { first, second })
        {
            var problems = DeckRules.Validate(setup.Hero, setup.Deck, format);
            if (problems.Count == 0)
                continue;

            Console.WriteLine($"{setup.Name}'s deck can't be used:");
            foreach (var problem in problems)
                Console.WriteLine($"  {problem}");
            return 1;
        }

        var game = new Game(new GameSetup
        {
            First = first,
            Second = second,
            Seed = seed,
            Cards = cards,
            Format = format,
            Choices = new ConsoleChoices(),
        });
        game.EventRaised += e =>
        {
            if (Describe(game, e) is { } text)
                Console.WriteLine($"  > {text}");
        };

        Console.WriteLine($"BrewStone — seed {seed}. Type 'help' for commands.");
        game.Start();

        while (game.Phase == GamePhase.Playing)
        {
            PrintState(game);
            Console.Write($"{game.CurrentPlayer.Name}> ");
            var line = Console.ReadLine();
            if (line is null)
                return 0;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;

            int? Arg(int index) => parts.Length > index && int.TryParse(parts[index], out var v) ? v : null;

            ActionResult? result = parts[0].ToLowerInvariant() switch
            {
                "play" or "p" when Arg(1) is { } id => Play(game, id, Arg(2), Arg(3)),
                "attack" or "a" when Arg(1) is { } attacker && Arg(2) is { } defender => game.Attack(attacker, defender),
                "power" or "hp" => Power(game, Arg(1)),
                "end" or "e" => game.EndTurn(),
                "quit" or "q" => null,
                _ => ActionResult.Fail(Help),
            };

            if (result is null)
                return 0;
            if (!result.Value.Success)
                Console.WriteLine($"  ! {result.Value.Error}");
        }

        Console.WriteLine(game.Winner is null ? "The game is a draw!" : $"{game.Winner.Name} wins!");
        return 0;
    }

    /// <summary>Plays a card, asking for the option first if it's a Choose One card.</summary>
    private static ActionResult? Play(Game game, int cardId, int? target, int? position)
    {
        var card = game.CurrentPlayer.Hand.FirstOrDefault(c => c.Id == cardId);
        var options = card is null ? Array.Empty<CardDefinition>() : game.GetOptions(card.Definition);
        if (options.Count == 0)
            return game.PlayCard(cardId, target, position);

        Console.WriteLine("  Choose One:");
        for (var i = 0; i < options.Count; i++)
            Console.WriteLine($"   {i + 1}) {options[i].Name} — {options[i].Text}");
        var option = ConsoleChoices.AskNumber(options.Count);
        return option is null ? null : game.PlayCard(cardId, target, position, option - 1);
    }

    /// <summary>Uses the hero power, asking for the option first if it's a Choose One power.</summary>
    private static ActionResult? Power(Game game, int? target)
    {
        var options = game.GetOptions(game.CurrentPlayer.HeroPower);
        if (options.Count == 0)
            return game.UseHeroPower(target);

        Console.WriteLine("  Choose One:");
        for (var i = 0; i < options.Count; i++)
            Console.WriteLine($"   {i + 1}) {options[i].Name} — {options[i].Text}");
        var option = ConsoleChoices.AskNumber(options.Count);
        return option is null ? null : game.UseHeroPower(target, option - 1);
    }

    /// <summary>mage | warlock | warrior (starter decks), random-&lt;class&gt; (random implemented cards) or a deck code.</summary>
    private static PlayerSetup Deck(string name, string playerName, CardDatabase cards, GameFormat? format, ulong seed) =>
        name.ToLowerInvariant() switch
        {
            var key when DeckSource.WitchwoodRecipes.ContainsKey(key) => new DeckSource(key).Build(cards, playerName, format, (int)(seed % int.MaxValue)),
            "mage" => StarterDecks.Mage(playerName, cards),
            "warlock" => StarterDecks.Warlock(playerName, cards),
            "warrior" => StarterDecks.Warrior(playerName, cards),
            var random when random.StartsWith("random-") && Enum.TryParse<CardClass>(random[7..], true, out var heroClass) =>
                RandomDeck.Build(cards, heroClass, playerName, format, (int)(seed % int.MaxValue)),
            _ => DeckCode.ToPlayerSetup(name, cards, playerName),
        };

    private static void PrintState(Game game)
    {
        var me = game.CurrentPlayer;
        var enemy = me.Opponent;

        Console.WriteLine();
        Console.WriteLine($"=== Turn {game.Turn}: {me.Name} ===");
        Console.WriteLine($"Enemy: {HeroLine(enemy)} | Hand {enemy.Hand.Count} | Deck {enemy.Deck.Count}");
        Console.WriteLine($"  Enemy board: {BoardLine(enemy, showReady: false)}");
        Console.WriteLine($"  Your board:  {BoardLine(me, showReady: true)}");
        if (enemy.Secrets.Count > 0)
            Console.WriteLine($"  Enemy secrets: {enemy.Secrets.Count}");
        if (me.Secrets.Count > 0)
            Console.WriteLine($"  Your secrets: {string.Join(", ", me.Secrets.Select(s => s.Definition.Name))}");
        var power = me.HeroPowerUsedThisTurn ? "used" : $"{game.GetHeroPowerCost(me)} mana";
        var heroReady = me.Hero.CanAttack ? " | hero can attack*" : "";
        Console.WriteLine($"You:   {HeroLine(me)} | Deck {me.Deck.Count} | Hero Power: {me.HeroPower.Name} ({power}){heroReady}");
        Console.WriteLine("  Hand:");
        foreach (var card in me.Hand)
        {
            var definition = card.Definition;
            var playable = game.CanPlayCard(card.Id) ? "*" : " ";
            var stats = definition.Type switch
            {
                CardType.Minion => $" {definition.Attack + card.BuffAttack}/{definition.Health + card.BuffHealth}",
                CardType.Weapon => $" {definition.Attack}/{definition.Durability} weapon",
                _ => "",
            };
            var text = string.IsNullOrEmpty(definition.Text) ? "" : $" — {definition.Text}";
            Console.WriteLine($"   {playable} #{card.Id,-3} {definition.Name} ({game.GetCost(card)}){stats}{text}");
        }
    }

    private static string HeroLine(Player player)
    {
        var hero = player.Hero;
        var armor = hero.Armor > 0 ? $" +{hero.Armor} armor" : "";
        var weapon = player.Weapon is { } w ? $" | {w.Name} {w.Attack}/{w.Durability}" : "";
        var frozen = hero.IsFrozen ? " (frozen)" : "";
        var locked = player.LockedMana > 0 ? $" ({player.LockedMana} locked)" : "";
        var overload = player.Overload > 0 ? $" (overload {player.Overload} next turn)" : "";
        return $"{hero.Name} [#{hero.Id}] {hero.Health} hp{armor}{frozen}{weapon} | Mana {player.Mana}/{player.MaxMana}{locked}{overload}";
    }

    private static string BoardLine(Player player, bool showReady)
    {
        if (player.Board.Count == 0)
            return "(empty)";

        return string.Join("  ", player.Board.Select(m =>
        {
            var flags = Enum.GetValues<Keyword>()
                .Where(k => k != Keyword.None && m.HasKeyword(k))
                .Select(k => k.ToString())
                .ToList();
            if (m.IsFrozen)
                flags.Add("frozen");
            if (m.IsSilenced)
                flags.Add("silenced");

            var flagText = flags.Count > 0 ? " " + string.Join(",", flags) : "";
            var ready = showReady && m.CanAttack ? "*" : "";
            return $"[#{m.Id} {m.Name} {m.Attack}/{m.Health}{flagText}]{ready}";
        }));
    }

    private static string Name(Game game, int id) => game.GetEntity(id) switch
    {
        Character c => c.Name,
        Card c => c.Definition.Name,
        Weapon w => w.Name,
        _ => $"#{id}",
    };

    private static string? Describe(Game game, GameEvent e)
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
            CardPlayed c when game.Cards.Get(c.CardDefinitionId).HasKeyword(Keyword.Secret) =>
                $"{P(c.PlayerIndex)} plays a Secret.",
            CardPlayed c => $"{P(c.PlayerIndex)} plays {C(c.CardDefinitionId)}"
                            + (c.TargetId is { } t ? $" targeting {Name(game, t)}." : "."),
            HeroPowerUsed h => $"{P(h.PlayerIndex)} uses {C(h.CardDefinitionId)}"
                               + (h.TargetId is { } t ? $" on {Name(game, t)}." : "."),
            StartingHeroPowerChanged h => $"{P(h.PlayerIndex)}: {C(h.SourceCardId)} changes the hero power to {C(h.AfterPowerId)} ({h.AfterCost} mana).",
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
            SecretRevealed s => $"Secret revealed: {C(s.CardDefinitionId)}!",
            SpellCountered s => $"{C(s.CardDefinitionId)} is countered.",
            AttackRedirected r => $"The attack is redirected to {Name(game, r.NewDefenderId)}.",
            MulliganDone m => m.ReplacedCardIds.Count > 0 ? $"{P(m.PlayerIndex)} replaces {m.ReplacedCardIds.Count} card(s)." : null,
            WeaponDestroyed w => $"{P(w.PlayerIndex)}'s {C(w.CardDefinitionId)} breaks.",
            _ => null,
        };
    }
}
