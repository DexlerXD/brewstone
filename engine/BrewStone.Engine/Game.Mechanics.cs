using BrewStone.Engine.Cards.Effects;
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
        RefreshAuras(); // Enrage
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
        Fire(TriggerEvent.Healed, target);
        RefreshAuras();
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

    /// <summary>Replaces a minion with a new one (no deathrattle, buffs are lost).</summary>
    public Minion Transform(Minion minion, CardDefinition into)
    {
        var player = minion.Controller;
        var position = player.Board.IndexOf(minion);
        var card = Register(new Card(NextId(), into, player));
        var replacement = Register(new Minion(card.Id, player, into, _nextPlayOrder++));
        replacement.IsSummoningSick = minion.IsSummoningSick;

        player.Board[position] = replacement;
        Raise(new MinionTransformed(player.Index, minion.Id, replacement.Id, into.Id));
        RefreshAuras();
        return replacement;
    }

    /// <summary>Returns a minion to its owner's hand as a fresh card (destroyed if the hand is full).</summary>
    public void ReturnToHand(Minion minion)
    {
        var player = minion.Controller;
        if (!player.Board.Remove(minion))
            return;

        Raise(new MinionReturnedToHand(player.Index, minion.Id, minion.Definition.Id));
        AddToHand(player, minion.Definition);
        RefreshAuras();
    }

    /// <summary>Summons an exact copy of a minion (buffs, damage, keywords) next to it.</summary>
    public Minion? SummonCopy(Minion original, int? position = null)
    {
        var player = original.Controller;
        var index = player.Board.IndexOf(original);
        var copy = Summon(player, original.Definition, position ?? (index >= 0 ? index + 1 : null));
        if (copy is null)
            return null;

        copy.BuffAttack = original.BuffAttack;
        copy.BuffHealth = original.BuffHealth;
        copy.Damage = original.Damage;
        copy.Keywords = original.Keywords;
        copy.IsSilenced = original.IsSilenced;
        RefreshAuras();
        return copy;
    }

    /// <summary>
    /// Collectible, implemented cards matching the filter (and the game's format, if any),
    /// sorted by id so the same seed always picks the same card.
    /// </summary>
    public IReadOnlyList<CardDefinition> RandomCardPool(Filter? filter) =>
        Cards.All
            .Where(Decks.DeckRules.IsDeckable)
            .Where(c => c.IsImplemented)
            .Where(c => Format is null || Format.Allows(c))
            .Where(c => filter is null || filter.Matches(c))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>Draws a random card matching the filter from the deck. Nothing happens if there is none.</summary>
    public Card? DrawMatching(Player player, Filter filter)
    {
        var matching = player.Deck.Where(c => filter.Matches(c.Definition)).ToList();
        if (matching.Count == 0)
            return null;

        var card = Rng.Pick(matching);
        player.Deck.Remove(card);

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, card.Definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardDrawn(player.Index, card.Id, card.Definition.Id));
        return card;
    }

    /// <summary>Summons a random minion matching the filter from the player's deck (Recruit).</summary>
    public Minion? Recruit(Player player, Filter? filter)
    {
        if (player.IsBoardFull)
            return null;

        var candidates = player.Deck
            .Where(c => c.Definition.Type == CardType.Minion && (filter is null || filter.Matches(c.Definition)))
            .ToList();
        if (candidates.Count == 0)
            return null;

        var card = Rng.Pick(candidates);
        player.Deck.Remove(card);
        return SummonFromCard(card, player.Board.Count);
    }

    /// <summary>Puts a new card into a random place in the deck.</summary>
    public void ShuffleIntoDeck(Player player, CardDefinition definition)
    {
        var card = Register(new Card(NextId(), definition, player));
        player.Deck.Insert(Rng.Next(player.Deck.Count + 1), card);
        Raise(new CardShuffledIntoDeck(player.Index, card.Id, definition.Id));
    }

    /// <summary>Gains mana crystals; empty ones fill up next turn. Capped at 10.</summary>
    public void GainManaCrystals(Player player, int amount, bool empty)
    {
        var gained = Math.Min(amount, Player.MaxManaCrystals - player.MaxMana);
        if (gained <= 0)
            return;

        player.MaxMana += gained;
        if (!empty)
            player.Mana = Math.Min(player.Mana + gained, Player.MaxManaCrystals);
        Raise(new ManaCrystalsGained(player.Index, gained, empty));
    }

    #region Weapons

    /// <summary>Changes the player's weapon attack/durability; it breaks at 0 durability.</summary>
    public void BuffWeapon(Player player, int attack, int durability)
    {
        if (player.Weapon is not { } weapon)
            return;

        weapon.Attack = Math.Max(0, weapon.Attack + attack);
        weapon.Durability += durability;
        Raise(new WeaponChanged(weapon.Id, weapon.Attack, weapon.Durability));
        if (weapon.Durability <= 0)
            DestroyWeapon(player);
    }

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
        RefreshAuras(); // "while you have a weapon"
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
        RefreshAuras();
        Enqueue("deathrattle", weapon, player, weapon.Definition.Deathrattle, weapon, position: null);
    }

    #endregion

    private static Keyword KeywordsOf(Entity? source) => source switch
    {
        Minion minion => minion.Keywords | minion.AuraKeywords,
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
