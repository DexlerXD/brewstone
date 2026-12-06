using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

internal static class Selectors
{
    /// <summary>Resolves a selector with its optional filter and random pick.</summary>
    public static IReadOnlyList<Character> Resolve(SelectorSpec spec, EffectContext ctx)
    {
        // Dormant minions are out of reach of every effect but their own (Sherazin's seed reviving itself).
        IEnumerable<Character> result = Resolve(spec.From, ctx)
            .Where(c => c is not Minion { IsDormant: true } || (spec.From == Selector.Self && c == ctx.Source));

        if (spec.Where is { } filter)
            result = result.Where(filter.Matches);

        if (spec.Random is { } count)
        {
            var alive = result.Where(c => !c.IsMortallyWounded).ToList();
            var picked = new List<Character>(count);
            for (var i = 0; i < count && alive.Count > 0; i++)
            {
                var choice = ctx.Game.Rng.Pick(alive);
                alive.Remove(choice);
                picked.Add(choice);
            }

            return picked;
        }

        return result as IReadOnlyList<Character> ?? result.ToList();
    }

    /// <summary>
    /// Characters a selector points to right now. Area effects include characters
    /// that are already mortally wounded (like in Hearthstone), random picks don't.
    /// </summary>
    public static IReadOnlyList<Character> Resolve(Selector selector, EffectContext ctx)
    {
        var game = ctx.Game;
        var me = ctx.Controller;
        var enemy = me.Opponent;
        var self = ctx.Source as Character;

        return selector switch
        {
            Selector.Target => ctx.Target is { } target ? new[] { target } : Array.Empty<Character>(),
            Selector.TargetAndFriendlyHero => ctx.Target is { } chosen
                ? new[] { chosen, me.Hero }.Distinct().ToList()
                : Array.Empty<Character>(),
            Selector.Self => new[] { self ?? me.Hero },
            Selector.EventSubject => ctx.EventSubject is Character subject and not Minion { IsMagneticPlay: true }
                ? new[] { subject }
                : Array.Empty<Character>(),
            Selector.FriendlyHero => new Character[] { me.Hero },
            Selector.EnemyHero => new Character[] { enemy.Hero },
            Selector.BothHeroes => new Character[] { me.Hero, enemy.Hero },
            Selector.AllCharacters => game.AllCharacters.ToList(),
            Selector.AllOtherCharacters => game.AllCharacters.Where(c => c != (self ?? me.Hero)).ToList(),
            Selector.AllMinions => game.AllMinions.ToList<Character>(),
            Selector.AllOtherMinions => game.AllMinions.Where(m => m != self).ToList<Character>(),
            Selector.EnemyCharacters => enemy.Characters.ToList(),
            Selector.EnemyMinions => enemy.Board.ToList<Character>(),
            Selector.FriendlyCharacters => me.Characters.ToList(),
            Selector.FriendlyMinions => me.Board.ToList<Character>(),
            Selector.OtherFriendlyMinions => me.Board.Where(m => m != self).ToList<Character>(),
            Selector.Adjacent => Adjacent(self as Minion),
            Selector.RandomEnemyMinion => PickRandom(game, enemy.Board),
            Selector.RandomEnemyCharacter => PickRandom(game, enemy.Characters),
            Selector.RandomFriendlyMinion => PickRandom(game, me.Board),
            Selector.RandomOtherFriendlyMinion => PickRandom(game, me.Board.Where(m => m != self)),
            Selector.AdjacentToTarget => Adjacent(ctx.Target as Minion),
            Selector.AdjacentToAttacker => Adjacent(game.CurrentAttack?.Attacker as Minion),
            Selector.AdjacentToDefender => Adjacent(game.CurrentAttack?.Defender as Minion),
            Selector.TargetAndAdjacent => ctx.Target is Minion t
                ? Adjacent(t).Prepend(t).ToList()
                : ctx.Target is { } hero ? new[] { hero } : Array.Empty<Character>(),
            Selector.OtherEnemyCharacters => enemy.Characters.Where(c => c != ctx.Target).ToList(),
            Selector.Attacker => game.CurrentAttack is { } a ? new[] { a.Attacker } : Array.Empty<Character>(),
            Selector.Defender => game.CurrentAttack is { } d ? new[] { d.Defender } : Array.Empty<Character>(),
            Selector.LastSummoned => game.LastSummoned is { } last && last.Controller.Board.Contains(last)
                ? new Character[] { last }
                : Array.Empty<Character>(),
            _ => throw new ArgumentOutOfRangeException(nameof(selector)),
        };
    }

    private static IReadOnlyList<Character> Adjacent(Minion? minion)
    {
        if (minion is null)
            return Array.Empty<Character>();

        var board = minion.Controller.Board;
        var index = board.IndexOf(minion);
        if (index < 0)
            return Array.Empty<Character>();

        var result = new List<Character>(2);
        if (index > 0)
            result.Add(board[index - 1]);
        if (index < board.Count - 1)
            result.Add(board[index + 1]);
        return result;
    }

    private static IReadOnlyList<Character> PickRandom(Game game, IEnumerable<Character> candidates)
    {
        var alive = candidates.Where(c => !c.IsMortallyWounded).ToList();
        return alive.Count == 0 ? Array.Empty<Character>() : new[] { game.Rng.Pick(alive) };
    }
}
