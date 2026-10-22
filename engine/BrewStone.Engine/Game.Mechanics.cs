using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Building blocks that card effects are made of.
/// Effects should change the game only through these methods,
/// so every change is reported as an event.
/// </summary>
public sealed partial class Game
{
    #region Damage and healing

    /// <summary>
    /// Deals damage, applying Divine Shield, armor and the source's
    /// Poisonous / Lifesteal / Freeze. Returns the damage actually dealt.
    /// </summary>
    public int DealDamage(Entity? source, Character target, int amount)
    {
        if (amount <= 0)
            return 0;

        if (target is Minion minion && minion.HasKeyword(Keyword.DivineShield))
        {
            minion.Keywords &= ~Keyword.DivineShield;
            Raise(new DivineShieldLost(minion.Id));
            return 0;
        }

        var toHealth = amount;
        if (target is Hero hero && hero.Armor > 0)
        {
            var absorbed = Math.Min(hero.Armor, amount);
            hero.Armor -= absorbed;
            toHealth -= absorbed;
        }

        target.Damage += toHealth;
        Raise(new DamageDealt(source?.Id, target.Id, amount));

        var keywords = KeywordsOf(source);
        if (keywords.HasFlag(Keyword.Poisonous) && target is Minion)
            target.IsPendingDestroy = true;
        if (keywords.HasFlag(Keyword.Lifesteal) && ControllerOf(source) is { } healer)
            Heal(source, healer.Hero, amount);
        if (keywords.HasFlag(Keyword.Freeze))
            Freeze(target);
        if (source is Minion { HasStealth: true } stealthed)
            RemoveStealth(stealthed);

        Fire(TriggerEvent.DamageTaken, target);
        return amount;
    }

    /// <summary>Restores health, up to the maximum. Returns the amount actually healed.</summary>
    public int Heal(Entity? source, Character target, int amount)
    {
        var healed = Math.Min(amount, target.Damage);
        if (healed <= 0)
            return 0;

        target.Damage -= healed;
        Raise(new Healed(source?.Id, target.Id, healed));
        return healed;
    }

    public void GainArmor(Player player, int amount)
    {
        if (amount <= 0)
            return;

        player.Hero.Armor += amount;
        Raise(new ArmorGained(player.Index, amount));
    }

    /// <summary>Marks a character for destruction; it dies at the next death check.</summary>
    public void Destroy(Character target) => target.IsPendingDestroy = true;

    #endregion

    #region Stats and keywords

    /// <summary>
    /// Changes attack/health. "This turn" buffs only give attack until the end of the turn.
    /// </summary>
    public void Buff(Character target, int attack, int health, bool thisTurn = false)
    {
        if (thisTurn)
        {
            target.TemporaryAttack += attack;
            health = 0;
        }
        else
        {
            target.BuffAttack += attack;
            target.BuffHealth += health;
        }

        Raise(new CharacterBuffed(target.Id, attack, health, thisTurn));
    }

    public void GiveKeywords(Minion minion, Keyword keywords)
    {
        minion.Keywords |= keywords;
        Raise(new KeywordsGained(minion.Id, keywords.ToString()));
    }

    public void Freeze(Character target)
    {
        target.IsFrozen = true;
        target.FrozenOnTurn = Turn;
        Raise(new CharacterFrozen(target.Id));
    }

    /// <summary>
    /// Removes all card text and enchantments: keywords, buffs, freeze,
    /// triggers, auras, deathrattle and spell damage.
    /// </summary>
    public void Silence(Minion minion)
    {
        var lostHealth = minion.BuffHealth;
        minion.BuffAttack = 0;
        minion.BuffHealth = 0;
        minion.TemporaryAttack = 0;
        if (lostHealth > 0)
            minion.Damage = Math.Max(0, minion.Damage - lostHealth);

        minion.Keywords = Keyword.None;
        minion.IsFrozen = false;
        minion.IsSilenced = true;
        Raise(new MinionSilenced(minion.Id));

        RefreshAuras();
    }

    private void RemoveStealth(Minion minion)
    {
        minion.Keywords &= ~Keyword.Stealth;
        Raise(new StealthLost(minion.Id));
    }

    #endregion

    #region Cards

    /// <summary>
    /// Draws the top card. An empty deck deals fatigue damage instead,
    /// a full hand burns the drawn card. Returns the card if it reached the hand.
    /// </summary>
    public Card? DrawCard(Player player)
    {
        if (player.Deck.Count == 0)
        {
            player.Fatigue++;
            Raise(new FatigueDamage(player.Index, player.Fatigue));
            DealDamage(null, player.Hero, player.Fatigue);
            return null;
        }

        var card = player.Deck[0];
        player.Deck.RemoveAt(0);

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, card.Definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardDrawn(player.Index, card.Id, card.Definition.Id));
        return card;
    }

    /// <summary>Creates a new card in hand (The Coin, generated cards). Lost if the hand is full.</summary>
    public Card? AddToHand(Player player, CardDefinition definition)
    {
        var card = Register(new Card(NextId(), definition, player));

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardAddedToHand(player.Index, card.Id, definition.Id));
        return card;
    }

    public Card? DiscardRandomCard(Player player)
    {
        if (player.Hand.Count == 0)
            return null;

        var card = Rng.Pick(player.Hand);
        player.Hand.Remove(card);
        Raise(new CardDiscarded(player.Index, card.Id, card.Definition.Id));
        return card;
    }

    /// <summary>Gives mana for this turn only (The Coin, Innervate).</summary>
    public void GainMana(Player player, int amount)
    {
        var before = player.Mana;
        player.Mana = Math.Min(player.Mana + amount, Player.MaxManaCrystals);
        Raise(new ManaGained(player.Index, player.Mana - before));
    }

    #endregion

    #region Minions

    /// <summary>Summons a new minion that wasn't played from hand (tokens etc.).</summary>
    public Minion? Summon(Player player, CardDefinition definition, int? position = null)
    {
        if (player.IsBoardFull)
            return null;

        var card = Register(new Card(NextId(), definition, player));
        var boardPosition = Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count);
        return SummonFromCard(card, boardPosition);
    }

    private Minion SummonFromCard(Card card, int position)
    {
        var player = card.Owner;
        // The minion keeps the card's id, so "card 12" becomes "minion 12".
        var minion = Register(new Minion(card.Id, player, card.Definition, _nextPlayOrder++));
        player.Board.Insert(position, minion);
        Raise(new MinionSummoned(player.Index, minion.Id, card.Definition.Id, position));

        RefreshAuras();
        Fire(TriggerEvent.MinionSummoned, minion);
        return minion;
    }

    #endregion

    #region Weapons

    /// <summary>Equips a new weapon, destroying the old one.</summary>
    public Weapon EquipWeapon(Player player, CardDefinition definition) =>
        EquipWeapon(Register(new Card(NextId(), definition, player)));

    private Weapon EquipWeapon(Card card)
    {
        var player = card.Owner;
        if (player.Weapon is not null)
            DestroyWeapon(player);

        // Like minions, the weapon keeps the card's id.
        var weapon = Register(new Weapon(card.Id, player, card.Definition));
        player.Weapon = weapon;
        Raise(new WeaponEquipped(player.Index, weapon.Id, card.Definition.Id));
        return weapon;
    }

    private void LoseDurability(Weapon weapon)
    {
        weapon.Durability--;
        Raise(new WeaponDurabilityLost(weapon.Id, weapon.Durability));
        if (weapon.Durability <= 0)
            DestroyWeapon(weapon.Owner);
    }

    public void DestroyWeapon(Player player)
    {
        if (player.Weapon is not { } weapon)
            return;

        player.Weapon = null;
        Raise(new WeaponDestroyed(player.Index, weapon.Id, weapon.Definition.Id));
        Enqueue("deathrattle", weapon, player, weapon.Definition.Deathrattle, weapon, position: null);
    }

    #endregion

    private static Keyword KeywordsOf(Entity? source) => source switch
    {
        Minion minion => minion.Keywords,
        Hero hero => hero.Controller.Weapon?.Definition.Keywords ?? Keyword.None,
        Weapon weapon => weapon.Definition.Keywords,
        Card card => card.Definition.Keywords,
        _ => Keyword.None,
    };

    private static Player? ControllerOf(Entity? entity) => entity switch
    {
        Character character => character.Controller,
        Card card => card.Owner,
        Weapon weapon => weapon.Owner,
        _ => null,
    };
}
