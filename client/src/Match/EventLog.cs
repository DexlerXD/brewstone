using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Client.Match;

/// <summary>Turns game events into log lines (BBCode) for the viewer.</summary>
public sealed class EventLog
{
    private readonly Func<string, string> _cardName;
    private readonly IReadOnlyList<string> _players;

    /// <param name="cardName">Card name by id (local card data, or names the server sent).</param>
    public EventLog(Func<string, string> cardName, IReadOnlyList<string> playerNames)
    {
        _cardName = cardName;
        _players = playerNames;
    }

    /// <param name="viewer">Who reads the log: the opponent's draws stay hidden unless <paramref name="reveal"/>.</param>
    public string? Describe(GameEvent e, EventsUpdate update, int viewer, bool reveal)
    {
        string P(int index) => $"[color=#{(index == viewer ? "9fd8ff" : "ffb38a")}]{Texts.Escape(_players[index])}[/color]";
        string C(string id) => $"[b]{Texts.Escape(_cardName(id))}[/b]";
        string N(int id) => update.Names.TryGetValue(id, out var name) ? $"[b]{Texts.Escape(name)}[/b]" : $"#{id}";
        bool Sees(int player) => reveal || player == viewer;

        return e switch
        {
            TurnStarted t => $"\n[color=#ffe14d]— Ход {t.Turn}: {P(t.PlayerIndex)} —[/color]",
            CardDrawn d when Sees(d.PlayerIndex) && d.CardDefinitionId.Length > 0 => $"{P(d.PlayerIndex)} берёт {C(d.CardDefinitionId)}.",
            CardDrawn d => $"{P(d.PlayerIndex)} берёт карту.",
            CardBurned b => $"{P(b.PlayerIndex)}: рука полна, {C(b.CardDefinitionId)} сгорает.",
            CardDiscarded d => $"{P(d.PlayerIndex)} сбрасывает {C(d.CardDefinitionId)}.",
            CardAddedToHand a when Sees(a.PlayerIndex) && a.CardDefinitionId.Length > 0 => $"{P(a.PlayerIndex)} получает {C(a.CardDefinitionId)}.",
            CardAddedToHand a => $"{P(a.PlayerIndex)} получает карту.",
            FatigueDamage f => $"{P(f.PlayerIndex)}: колода пуста! Усталость {f.Amount}.",
            CardPlayed c when c.CardDefinitionId.Length == 0 || (!Sees(c.PlayerIndex) && update.Events.Any(
                                  s => s is SecretPlayed sp && sp.CardId == c.CardId)) => $"{P(c.PlayerIndex)} разыгрывает секрет.",
            CardPlayed c => $"{P(c.PlayerIndex)} разыгрывает {C(c.CardDefinitionId)}"
                            + (c.TargetId is { } t ? $" → {N(t)}." : "."),
            HeroPowerUsed h => $"{P(h.PlayerIndex)}: сила героя {C(h.CardDefinitionId)}" + (h.TargetId is { } t ? $" → {N(t)}." : "."),
            MinionSummoned s => $"Призвано: {C(s.CardDefinitionId)} ({P(s.PlayerIndex)}).",
            AttackDeclared a => $"{N(a.AttackerId)} атакует {N(a.DefenderId)}.",
            DamageDealt d => $"{N(d.TargetId)}: [color=#ff7b6b]−{d.Amount}[/color]" + (d.SourceId is { } s && s != d.TargetId ? $" (от {N(s)})." : "."),
            Healed h => $"{N(h.TargetId)}: [color=#6ee36a]+{h.Amount}[/color] здоровья.",
            ArmorGained a => $"{P(a.PlayerIndex)} получает {a.Amount} брони.",
            DivineShieldLost d => $"{N(d.MinionId)} теряет божественный щит.",
            StealthLost s => $"{N(s.MinionId)} теряет маскировку.",
            CharacterFrozen f => $"{N(f.CharacterId)} заморожен.",
            MinionSilenced s => $"{N(s.MinionId)}: немота.",
            CharacterBuffed b when b.Attack != 0 || b.Health != 0 =>
                $"{N(b.CharacterId)} получает {Signed(b.Attack)}/{Signed(b.Health)}{(b.ThisTurn ? " до конца хода" : "")}.",
            KeywordsGained k => $"{N(k.MinionId)} получает: {k.Keywords}.",
            MinionDied m => $"[color=#b5a98f]{C(m.CardDefinitionId)} погибает.[/color]",
            WeaponEquipped w => $"{P(w.PlayerIndex)} берёт оружие {C(w.CardDefinitionId)}.",
            WeaponDestroyed w => $"Оружие {C(w.CardDefinitionId)} ({P(w.PlayerIndex)}) ломается.",
            MinionTransformed t => $"{N(t.OldMinionId)} превращается в {C(t.CardDefinitionId)}.",
            MinionReturnedToHand r => $"{C(r.CardDefinitionId)} возвращается в руку.",
            MinionControlChanged c => $"{N(c.MinionId)} переходит к {P(c.NewPlayerIndex)}.",
            SecretRevealed s => $"[color=#ffe14d]Секрет: {C(s.CardDefinitionId)}![/color]",
            SecretDestroyed s => $"Секрет {C(s.CardDefinitionId)} уничтожен.",
            SpellCountered s => $"{C(s.CardDefinitionId)} отменено.",
            AttackRedirected r => $"Атака перенаправлена на {N(r.NewDefenderId)}.",
            CardShuffledIntoDeck s when Sees(s.PlayerIndex) && s.CardDefinitionId.Length > 0 => $"{C(s.CardDefinitionId)} замешивается в колоду ({P(s.PlayerIndex)}).",
            CardShuffledIntoDeck s => $"В колоду {P(s.PlayerIndex)} замешана карта.",
            CardTransformedInHand t when Sees(t.PlayerIndex) && t.CardDefinitionId.Length > 0 => $"Карта в руке становится {C(t.CardDefinitionId)}.",
            HeroReplaced h => $"{P(h.PlayerIndex)} становится {C(h.CardDefinitionId)}!",
            StartingHeroPowerChanged h => $"{P(h.PlayerIndex)}: {C(h.SourceCardId)} — сила героя {C(h.AfterPowerId)}, стоимость {h.AfterCost}.",
            HeroPowerReplaced h => $"{P(h.PlayerIndex)}: новая сила героя {C(h.HeroPowerId)}.",
            ManaCrystalsGained m => $"{P(m.PlayerIndex)} получает {m.Amount} кристалл(а) маны.",
            ManaGained m => $"{P(m.PlayerIndex)} получает {m.Amount} маны.",
            ManaCrystalsDestroyed m => $"{P(m.PlayerIndex)} теряет {m.Amount} кристалл(а) маны.",
            MulliganDone m => $"{P(m.PlayerIndex)} меняет карт: {m.ReplacedCardIds.Count}.",
            ChoiceMade c when Sees(c.PlayerIndex) && c.Chosen >= 0 && c.Chosen < c.Options.Count => $"{P(c.PlayerIndex)} выбирает {C(c.Options[c.Chosen])}.",
            ChoiceMade c => $"{P(c.PlayerIndex)} делает выбор.",
            CardExpired x when Sees(x.PlayerIndex) && x.CardDefinitionId.Length > 0 => $"{C(x.CardDefinitionId)} исчезает из руки ({P(x.PlayerIndex)}).",
            CardExpired x => $"Карта исчезает из руки {P(x.PlayerIndex)}.",
            CardRevealed r => $"[color=#ffe14d]{P(r.PlayerIndex)} показывает карту из колоды: {C(r.CardDefinitionId)}.[/color]",
            CardDestroyed d => $"[color=#b5a98f]{C(d.CardDefinitionId)} уничтожена ({(d.FromHand ? "рука" : "колода")} {P(d.PlayerIndex)}).[/color]",
            DormancyChanged d => d.Dormant ? $"{N(d.MinionId)} погружается в сон." : $"[color=#ffe14d]{N(d.MinionId)} пробуждается![/color]",
            QuestStarted q => $"{P(q.PlayerIndex)} начинает задание {C(q.CardDefinitionId)} (0/{q.Goal}).",
            QuestProgress q => $"Задание {P(q.PlayerIndex)}: {q.Progress}/{q.Goal}.",
            QuestCompleted q => $"[color=#ffe14d]{P(q.PlayerIndex)} выполняет задание! Награда: {C(q.RewardId)}.[/color]",
            SpellCastByEffect s when s.CardDefinitionId.Length == 0 => $"{P(s.PlayerIndex)}: срабатывает секрет.",
            SpellCastByEffect s => $"{P(s.PlayerIndex)}: срабатывает {C(s.CardDefinitionId)}" + (s.TargetId is { } t ? $" → {N(t)}." : "."),
            BattlecryRepeated b => $"{P(b.PlayerIndex)}: повторяется боевой клич {C(b.CardDefinitionId)}" + (b.TargetId is { } t ? $" → {N(t)}." : "."),
            CthunBuffed c => $"К'Тун {P(c.PlayerIndex)}: " + string.Join(", ",
                new[] { c.Attack != 0 || c.Health != 0 ? $"{Signed(c.Attack)}/{Signed(c.Health)}" : null, c.Taunt ? "провокация" : null }
                    .Where(x => x is not null)) + ".",
            ExtraTurnGained x => $"[color=#ffe14d]{P(x.PlayerIndex)} получает дополнительный ход![/color]",
            DecksSwapped => "[color=#ffe14d]Игроки меняются колодами![/color]",
            CheatUsed c => $"[color=#c58cff]Чит ({P(c.PlayerIndex)}): {Texts.Escape(c.What)}[/color]",
            GameOver g => g.WinnerIndex is { } w ? $"\n[color=#ffe14d][b]Победа: {P(w)}![/b][/color]" : "\n[color=#ffe14d][b]Ничья![/b][/color]",
            _ => null,
        };
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
