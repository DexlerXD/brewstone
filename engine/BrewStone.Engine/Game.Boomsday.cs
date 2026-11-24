using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

public sealed partial class Game
{
    internal void DoomAtTurnEnd(Minion minion, Player? turnOwner = null)
    {
        var trigger = new TriggerSpec
        {
            Event = TriggerEvent.TurnEnd,
            Scope = turnOwner is null ? TriggerScope.Any : TriggerScope.Friendly,
            Effects = new[] { new DestroyEffect { To = Selector.Self } },
        };
        minion.ExtraTriggers.Add((trigger, turnOwner ?? minion.Controller, NextOrder()));
    }

    private void PrepareSpell(Card card)
    {
        card.SpellDamageBonus = card.Owner.NextSpellDamage;
        card.Owner.NextSpellDamage = 0;
        card.CastsTwice = card.Owner.NextSpellTwice;
        card.Owner.NextSpellTwice = false;
    }

    private void RememberTargetedSpell(Player player, CardDefinition spell, Character? target)
    {
        if (target is not Minion minion || minion.Controller != player) return;
        player.SpellsCastOnOwnMinions.Add(spell);
        minion.SpellsCastOnThis.Add(spell);
    }

    private void RepeatSpell(Card original, CardDefinition played, Character? target)
    {
        if (!original.CastsTwice || original.IsCountered) return;
        original.CastsTwice = false;
        var repeat = Register(new Card(NextId(), played, original.Owner)
        {
            CreatedBy = original.Definition.Id,
            // In the 12.x interaction Electra's extra cast does not inherit Omega Mind.
            SuppressSpellLifesteal = true,
        });
        original.Owner.Overload += original.Definition.Overload;
        original.Owner.OverloadedThisGame += original.Definition.Overload;
        CastSpell(original.Owner, played with { ChooseOne = Array.Empty<string>() }, repeat, target,
            retainTarget: true, randomChoices: false);
    }

    private void CycleHeroPower(Player player)
    {
        if (player.CyclingHeroPowers.Count == 0) return;
        var pool = player.CyclingHeroPowers.Where(id => id != player.HeroPower.Id).ToList();
        if (pool.Count > 0) ReplaceHeroPower(player, Cards.Get(Rng.Pick(pool)));
    }

    internal void GainTemporaryManaCrystal(Player player)
    {
        if (player.MaxMana < Player.MaxManaCrystals)
        {
            player.MaxMana++;
            player.TemporaryManaCrystals++;
        }
        player.Mana = Math.Min(Player.MaxManaCrystals, player.Mana + 1);
        Raise(new ManaGained(player.Index, 1));
    }

    /// <summary>A minion copy prepared before it enters play and before its summon listeners.</summary>
    internal Minion? SummonMinionCopy(Player player, Minion original, int? position = null, int? attack = null, int? health = null)
    {
        if (player.IsBoardFull) return null;
        var card = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        return SummonFromCard(card, Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count), prepare: copy =>
        {
            copy.MagneticUpgrades.AddRange(original.MagneticUpgrades.Select(u => u.Copy()));
            copy.Enchantments.AddRange(original.Enchantments.Select(e => e.Copy()));
            copy.BaseAttack = original.BaseAttack; copy.BaseMaxHealth = original.BaseMaxHealth;
            copy.ChosenMinionId = original.ChosenMinionId; copy.ChosenCurseId = original.ChosenCurseId;
            copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
            copy.BonusSpellDamage = original.BonusSpellDamage;
            copy.TemporaryAttack = original.TemporaryAttack;
            copy.Remembered.AddRange(original.Remembered); copy.RememberedOwners.AddRange(original.RememberedOwners);
            copy.SpellsCastOnThis.AddRange(original.SpellsCastOnThis);
            foreach (var (trigger, owner, _) in original.ExtraTriggers) copy.ExtraTriggers.Add((trigger, owner, NextOrder()));
            copy.BuffAttack = original.BuffAttack; copy.BuffHealth = original.BuffHealth;
            copy.Damage = original.Damage; copy.Keywords = original.Keywords; copy.IsSilenced = original.IsSilenced;
            if (attack is { } a)
            {
                copy.BaseAttack = a; copy.BuffAttack = 0; copy.TemporaryAttack = 0;
                foreach (var e in copy.Enchantments) { e.Attack = 0; e.SetAttack = null; }
            }
            if (health is { } h)
            {
                copy.BaseMaxHealth = h; copy.BuffHealth = 0; copy.Damage = 0;
                foreach (var e in copy.Enchantments) { e.Health = 0; e.SetHealth = null; }
            }
            if ((attack is not null || health is not null) && CurrentEffectCardId() is { } source)
                copy.Enchantments.Add(new Enchantment { SourceCardId = source, SetAttack = attack, SetHealth = health });
        });
    }
}
