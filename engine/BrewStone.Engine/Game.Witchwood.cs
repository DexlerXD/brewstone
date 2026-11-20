using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

public sealed partial class Game
{
    internal bool PutSecret(Player player, CardDefinition definition, Card? existing = null)
    {
        if (player.Secrets.Count >= Player.MaxSecrets || player.Secrets.Any(c => c.Definition.Id == definition.Id)) return false;
        var card = existing ?? Register(new Card(NextId(), definition, player) { CreatedBy = CurrentEffectCardId() });
        card.Order = NextOrder(); player.Secrets.Add(card);
        Raise(new SecretPlayed(player.Index, card.Id)); return true;
    }

    internal void TransformInDeck(Card card, CardDefinition into)
    {
        var index = card.Owner.Deck.IndexOf(card);
        if (index < 0) return;
        var replacement = Register(new Card(NextId(), into, card.Owner));
        // V18: Transform-in-deck is a transformation (not a copy), but for consistency with
        // transform-in-hand mechanics like Infuse/Corrupt, enchantments are preserved.
        CopyCardProperties(card, replacement, copyEnchantments: true);
        replacement.StartedInDeck = card.StartedInDeck;
        card.Owner.Deck[index] = replacement;
        // Deck transformations do not reveal the resulting card to either player.
    }

    internal void ReplayBattlecry(CardDefinition definition, Minion source)
    {
        var player = source.Controller;
        Character? target = null;
        if (definition.Target != TargetType.None)
        {
            var candidates = GetValidTargets(definition, player).Where(c => c != source).ToList();
            if (candidates.Count > 0) target = Rng.Pick(candidates);
        }
        Raise(new BattlecryRepeated(player.Index, source.Id, definition.Id, target?.Id));
        _randomChoices++;
        try { RunEffects(definition.OnPlay, new EffectContext(this, player, source, target)); }
        finally { _randomChoices--; }
        ForcedDeathPhase();
    }

    internal void WeakenUntilNextTurn(Minion minion, Player caster)
    {
        minion.BuffAttack -= 2;
        minion.Enchantments.Add(new Enchantment { SourceCardId = CurrentEffectCardId()!, Attack = -2, ExpiresAtStartOf = caster.Index });
        Raise(new CharacterBuffed(minion.Id, -2, 0, false));
    }
}
