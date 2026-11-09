using BrewStone.Engine.Events;

namespace BrewStone.Engine.Hosting;

/// <summary>
/// Cuts a <see cref="SessionUpdate"/> down to what one player may know: their own view only,
/// no names or ids of cards in the other player's hand, deck and secrets, no peeking at the
/// other player's mulligan or Discover options, and only their own refusals.
/// This is what a server sends to each player.
/// </summary>
public static class Visibility
{
    /// <returns>The update for <paramref name="player"/>, or null if they shouldn't get it at all.</returns>
    public static SessionUpdate? ForPlayer(SessionUpdate update, int player)
    {
        var views = new[] { update.Views[player] };
        return update switch
        {
            EventsUpdate events => ForPlayer(events, player) with { Views = views },
            PromptUpdate prompt => new PromptUpdate(HideFrom(prompt.Prompt, player))
            {
                Views = views,
                Others = prompt.Others.Select(p => HideFrom(p, player)).ToList(),
            },
            CommandFailed failed when failed.Player != player => null,
            _ => update with { Views = views },
        };
    }

    private static EventsUpdate ForPlayer(EventsUpdate update, int player)
    {
        var hidden = update.HiddenFrom.Count > player ? update.HiddenFrom[player].ToHashSet() : new HashSet<int>();
        // Removed cards are no longer in the snapshot's hand/deck sets. Concealed replacements
        // must still hide their identities, names and earlier hand-stat snapshots in this update.
        hidden.UnionWith(update.Events.OfType<CardDestroyed>().Where(d => !d.Reveal && d.PlayerIndex != player).Select(d => d.CardId));
        bool Hidden(int cardId) => hidden.Contains(cardId);

        var events = update.Events.Select(e => e switch
        {
            CardDestroyed d when !d.Reveal && d.PlayerIndex != player => d with { CardDefinitionId = "" },
            CardDrawn d when Hidden(d.CardId) => d with { CardDefinitionId = "" },
            CardAddedToHand a when Hidden(a.CardId) => a with { CardDefinitionId = "" },
            CardShuffledIntoDeck s when Hidden(s.CardId) => s with { CardDefinitionId = "" },
            CardTransformedInHand t when Hidden(t.NewCardId) => t with { CardDefinitionId = "" },
            CardPlayed c when Hidden(c.CardId) => c with { CardDefinitionId = "", CreatedBy = null, Text = null },
            // A Secret cast by an effect (Yogg-Saron) stays secret.
            SpellCastByEffect c when Hidden(c.CardId) => c with { CardDefinitionId = "" },
            CardExpired x when x.PlayerIndex != player => x with { CardDefinitionId = "" },
            ChoiceMade c when c.PlayerIndex != player => c with { Options = Array.Empty<string>(), Chosen = -1 },
            _ => e,
        }).ToList();

        var names = update.Names.Where(n => !Hidden(n.Key)).ToDictionary(n => n.Key, n => n.Value);
        // Costs of the other player's cards in hand aren't for us.
        var stats = update.Stats.Select(s => s is null || s.Hand.Count == 0 || !s.Hand.Any(h => Hidden(h.Id))
            ? s
            : s with { Hand = s.Hand.Where(h => !Hidden(h.Id)).ToList() }).ToList();
        return new EventsUpdate(events, names) { Views = update.Views, Stats = stats };
    }

    private static Prompt HideFrom(Prompt prompt, int player) => prompt.Player == player ? prompt : Hide(prompt);

    /// <summary>The other player's prompt without its cards: only that they are choosing.</summary>
    private static Prompt Hide(Prompt prompt) => prompt switch
    {
        MulliganPrompt m => new MulliganPrompt(Array.Empty<CardInfo>(), Array.Empty<int>()) { Player = m.Player },
        ChoicePrompt c => new ChoicePrompt(c.Kind, Array.Empty<CardInfo>(), c.SourceName) { Player = c.Player },
        _ => prompt,
    };
}
