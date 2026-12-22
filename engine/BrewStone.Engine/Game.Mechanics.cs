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
    // V20: detached weapons wait for the next death batch, including multiple replacements.
    private readonly List<Weapon> _replacedWeapons = new();

    #region Damage and healing

    /// <summary>
    /// Deals damage, applying Divine Shield, armor and the source's
    /// Poisonous / Lifesteal / Freeze. Returns the damage actually dealt.
    /// </summary>
    /// <param name="keywords">Overrides the source's keywords (a Hero Power with Lifesteal).</param>
    public int DealDamage(Entity? source, Character target, int amount, Keyword? keywords = null) =>
        DealDamageCore(source, target, amount, keywords, null);

    private int DealDamageCore(Entity? source, Character target, int amount, Keyword? keywords, Weapon? attackingWeapon)
    {
        if (amount <= 0)
            return 0;

        if (IsUntouchable(target))
            return 0;
        if (target is Minion hit)
            target = ResolveDamageRecipient(hit);
        if (target is Hero endangered && !endangered.IsImmune && amount >= endangered.Health + endangered.Armor)
            RunFatalDamageSecrets(endangered);
        if (IsUntouchable(target))
            return 0;

        // The Damage Event is not prevented from here on: a minion dealing it loses Stealth, even if
        // Divine Shield or Commanding Shout brings the damage to 0 (rulebook DH2a, DH5). From patch
        // 11.0 only attacking breaks Stealth (V13).
        if (Rules.AbilityDamageBreaksStealth && source is Minion { HasStealth: true } stealthed)
            RemoveStealth(stealthed);

        // Commanding Shout: the minion stays at 1 Health.
        if (target is Minion survivor && HasFlag(survivor.Controller, PlayerFlag.MinionsSurvive))
            amount = Math.Min(amount, Math.Max(0, survivor.Health - 1));
        if (amount <= 0)
            return 0;

        if (target is Minion minion && minion.HasKeyword(Keyword.DivineShield))
        {
            minion.Keywords &= ~Keyword.DivineShield;
            Raise(new DivineShieldLost(minion.Id));
            Fire(TriggerEvent.DivineShieldLost, minion);
            return 0;
        }

        var toHealth = amount;
        if (target is Hero hero && hero.Armor > 0)
        {
            var absorbed = Math.Min(hero.Armor, amount);
            hero.Armor -= absorbed;
            toHealth -= absorbed;
        }

        if (target is Hero damagedHero)
        {
            damagedHero.Controller.HeroDamagedThisTurn = true;
            damagedHero.Controller.HeroDamageTakenThisTurn += amount;
        }
        // Snapshot before poison, healing and later hits in the same damage batch.
        Entity? overkill = null;
        if (target is Minion { IsMortallyWounded: false } && toHealth > target.Health
            && ControllerOf(source) == CurrentPlayer)
            overkill = attackingWeapon ?? source;
        var aliveMinion = target is Minion { IsMortallyWounded: false };
        target.Damage += toHealth;
        Raise(new DamageDealt(source?.Id, target.Id, amount));

        keywords ??= KeywordsOf(source);
        if (keywords.Value.HasFlag(Keyword.Poisonous) && target is Minion)
            target.IsPendingDestroy = true;
        if (keywords.Value.HasFlag(Keyword.Lifesteal) && ControllerOf(source) is { } healer)
            Heal(source, healer.Hero, amount);
        if (keywords.Value.HasFlag(Keyword.Freeze))
            Freeze(target);

        Fire(TriggerEvent.DamageTaken, target, cause: source, amount: amount, overkill: overkill);
        // Hero attacks and hero powers share a source entity. Check the resolving effect.
        if (source is Hero caster && EffectSources.TryPeek(out var effect)
            && effect.IsHeroPower && effect.Source == source)
        {
            caster.Controller.HeroPowerDamageThisGame += amount;
            if (aliveMinion && target.IsMortallyWounded)
                Fire(TriggerEvent.HeroPowerKilledMinion, target, cause: caster, amount: amount);
        }
        return amount;
    }

    // V21. Interception changes the recipient of one hit, never its source or keywords.
    // The board is a line: excluding the previous position prevents every possible cycle.
    private static Minion ResolveDamageRecipient(Minion hit)
    {
        var board = hit.Controller.Board;
        var index = board.IndexOf(hit);
        var previous = -1;
        while (index >= 0 && !hit.IsImmune)
        {
            var next = -1;
            for (var i = index - 1; i <= index + 1; i += 2)
            {
                if (i < 0 || i >= board.Count || i == previous)
                    continue;
                var candidate = board[i];
                if (!candidate.IsSilenced && !candidate.IsDormant && candidate.Definition.InterceptsAdjacentDamage
                    && (next < 0 || candidate.Order < board[next].Order))
                    next = i;
            }
            if (next < 0)
                break;
            previous = index;
            index = next;
            hit = board[index];
        }
        return hit;
    }

    /// <summary>Immune, dormant, or a hero during its own turn with Violet Illusionist.</summary>
    private bool IsUntouchable(Character target) =>
        target.IsImmune
        || target is Minion { IsDormant: true }
        || (target is Hero hero && CurrentPlayer == hero.Controller && HasFlag(hero.Controller, PlayerFlag.HeroImmuneOnYourTurn));

    /// <summary>Restores health, up to the maximum. Returns the amount actually healed.</summary>
    public int Heal(Entity? source, Character target, int amount)
    {
        if (ControllerOf(source) is { } owner)
            amount *= 1 << CountFlag(owner, PlayerFlag.DoubleHealing);
        // Auchenai Soulpriest, Embrace the Shadow: healing hurts instead. That damage isn't Lifesteal
        // damage, so a Lifesteal heal turned into damage hurts the hero once instead of looping
        // (like in Hearthstone since patch 9.0).
        if (amount > 0 && ControllerOf(source) is { } healer && HasFlag(healer, PlayerFlag.HealingDamages))
            return DealDamage(source, target, amount, KeywordsOf(source) & ~Keyword.Lifesteal);

        if (target is Minion { IsDormant: true })
            return 0;

        var healed = Math.Min(amount, target.Damage);
        if (healed <= 0)
            return 0;

        target.Damage -= healed;
        if (ControllerOf(source) is { } restoringPlayer)
            restoringPlayer.HealthRestoredThisGame += healed;
        if (target is Hero hero)
            hero.Controller.HeroHealedThisTurn = true;
        Raise(new Healed(source?.Id, target.Id, healed));
        Fire(TriggerEvent.Healed, target, cause: source, amount: healed);
        return healed;
    }

    public void GainArmor(Player player, int amount)
    {
        if (amount <= 0)
            return;

        player.Hero.Armor += amount;
        Raise(new ArmorGained(player.Index, amount));
        Fire(TriggerEvent.ArmorGained, player.Hero, amount: amount);
    }

    /// <summary>Marks a character for destruction; it dies at the next death check. Dormant minions can't be destroyed.</summary>
    public void Destroy(Character target)
    {
        if (target is not Minion { IsDormant: true })
            target.IsPendingDestroy = true;
    }

    #endregion

    #region Stats and keywords

    /// <summary>The card the running effect comes from (a Hero Power for Hero Power effects).</summary>
    private string? CurrentEffectCardId()
    {
        if (EffectSources.Count == 0)
            return null;

        var context = EffectSources.Peek();
        if (context.EnchantmentCardId is { } shownAs)
            return shownAs;
        if (context.IsHeroPower)
            return context.Controller.HeroPower.Id;
        return context.Source switch
        {
            Card card => card.Definition.Id,
            Minion minion => minion.Definition.Id,
            Weapon weapon => weapon.Definition.Id,
            Hero hero => hero.Definition.Id,
            _ => null,
        };
    }

    /// <summary>
    /// Remembers a change for showing it on the card. The same change from the same card again
    /// counts up (two Blessings of Kings: "×2 +4/+4").
    /// </summary>
    private void Enchant(List<Enchantment> list, int attack = 0, int health = 0, Keyword keywords = Keyword.None,
        bool thisTurn = false, CardDefinition? deathrattle = null, bool givesDeathrattle = false)
    {
        if (CurrentEffectCardId() is not { } source || (attack == 0 && health == 0 && keywords == Keyword.None && !givesDeathrattle))
            return;

        var added = new Enchantment
        {
            SourceCardId = source,
            Attack = attack,
            Health = health,
            Keywords = keywords,
            ThisTurn = thisTurn,
            Deathrattle = givesDeathrattle,
            DeathrattleCardId = deathrattle?.Id,
        };
        if (list.FirstOrDefault(added.IsSameAs) is { } same)
            same.Count++;
        else
            list.Add(added);
    }

    /// <summary>Gives a minion an extra Deathrattle (Living Spores; <paramref name="from"/>: whose it was, Seeping Oozeling).</summary>
    public void GiveDeathrattle(Minion minion, IReadOnlyList<EffectSpec> deathrattle, CardDefinition? from = null)
    {
        minion.ExtraDeathrattles.Add((deathrattle, NextOrder()));
        Enchant(minion.Enchantments, deathrattle: from, givesDeathrattle: true);
    }

    /// <summary>The same for a card in hand; the minion gets it when played (Val'anyr).</summary>
    public void GiveDeathrattle(Card card, IReadOnlyList<EffectSpec> deathrattle)
    {
        card.ExtraDeathrattles.Add(deathrattle);
        Enchant(card.Enchantments, givesDeathrattle: true);
    }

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

        Enchant(target.Enchantments, attack, health, thisTurn: thisTurn);

        Raise(new CharacterBuffed(target.Id, attack, health, thisTurn));
    }

    /// <summary>Sets attack and/or health to a value, removing earlier buffs (Humility, Equality, Sunkeeper Tarim).</summary>
    public void SetStats(Character target, int? attack, int? health)
    {
        if (attack is { } newAttack)
        {
            target.BaseAttack = newAttack;
            target.BuffAttack = 0;
            target.TemporaryAttack = 0;
        }

        if (health is { } newHealth)
        {
            target.BaseMaxHealth = newHealth;
            target.BuffHealth = 0;
            target.Damage = 0;
        }

        // Earlier buffs of what was set are gone.
        foreach (var earlier in target.Enchantments)
        {
            if (attack is not null)
                (earlier.Attack, earlier.SetAttack) = (0, null);
            if (health is not null)
                (earlier.Health, earlier.SetHealth) = (0, null);
        }

        target.Enchantments.RemoveAll(e => e.IsEmpty);
        if (CurrentEffectCardId() is { } source)
            target.Enchantments.Add(new Enchantment { SourceCardId = source, SetAttack = attack, SetHealth = health });

        Raise(new StatsSet(target.Id, attack, health));
    }

    /// <summary>Changes the cost of one card (Corridor Creeper getting cheaper in hand).</summary>
    public void ChangeCost(Card card, int amount)
    {
        card.CostChange += amount;
        Raise(new CardCostChanged(card.Owner.Index, card.Id, amount));
    }

    /// <summary>Summons a minion straight from the deck (Patches the Pirate, Y'Shaarj).</summary>
    public Minion? SummonFromDeck(Card card)
    {
        var player = card.Owner;
        if (player.IsBoardFull || !player.Deck.Remove(card))
            return null;
        return SummonFromCard(card, player.Board.Count);
    }

    public void RemoveKeywords(Minion minion, Keyword keywords)
    {
        minion.Keywords &= ~keywords;
        Raise(new KeywordsLost(minion.Id, keywords.ToString()));
    }

    /// <summary>Buffs a card in hand; a minion summoned from it keeps the bonus.</summary>
    public void BuffInHand(Card card, int attack, int health)
    {
        card.BuffAttack += attack;
        card.BuffHealth += health;
        Enchant(card.Enchantments, attack, health);
        Raise(new CardBuffedInHand(card.Owner.Index, card.Id, attack, health));
    }

    public void ReplaceHeroPower(Player player, CardDefinition heroPower)
    {
        if (!player.CyclingHeroPowers.Contains(heroPower.Id)) player.CyclingHeroPowers = Array.Empty<string>();
        player.HeroPower = heroPower;
        player.CurrentHeroPowerCost = null;
        player.HeroPowerOrder = NextOrder();
        player.HeroPowerUsedThisTurn = false;
        if (!StartingPowerChangesPending) Raise(new HeroPowerReplaced(player.Index, heroPower.Id));
    }

    public void GiveKeywords(Minion minion, Keyword keywords, int? expiresAtStartOf = null)
    {
        minion.Keywords |= keywords;
        if (expiresAtStartOf is { } player)
            minion.Enchantments.Add(new Enchantment
            {
                SourceCardId = CurrentEffectCardId() ?? minion.Definition.Id,
                Keywords = keywords, ExpiresAtStartOf = player,
            });
        else
            Enchant(minion.Enchantments, keywords: keywords);
        Raise(new KeywordsGained(minion.Id, keywords.ToString()));
    }

    public void Freeze(Character target)
    {
        if (target is Minion { IsDormant: true })
            return;

        target.IsFrozen = true;
        target.FrozenOnTurn = Turn;
        Raise(new CharacterFrozen(target.Id));
        Fire(TriggerEvent.Frozen, target);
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

        // Stats set by an effect (Barnes' 1/1 copy, Humility, Crystal Core) go back to the printed ones.
        minion.BaseAttack = minion.Definition.Attack;
        if (minion.BaseMaxHealth != minion.Definition.Health)
        {
            minion.BaseMaxHealth = minion.Definition.Health;
            if (minion.Health <= 0 && !minion.IsPendingDestroy)
                minion.Damage = Math.Max(0, minion.MaxHealth - 1);
        }

        minion.Keywords = Keyword.None;
        minion.Enchantments.Clear();
        minion.DollCurses.Clear();
        minion.ChosenMinionId = null; minion.ChosenCurseId = null;
        minion.IsFrozen = false;
        minion.DestroyAtTurnStartOf = null;
        minion.ExtraDeathrattles.Clear();
        minion.ExtraTriggers.Clear();
        minion.SpellsCastOnThis.Clear();
        minion.MagneticUpgrades.Clear();
        minion.BonusSpellDamage = 0;
        minion.IsSilenced = true;
        Raise(new MinionSilenced(minion.Id));

        RefreshAuras();
    }

    private void RemoveStealth(Character character)
    {
        if (character is Minion minion) minion.Keywords &= ~Keyword.Stealth;
        else if (character is Hero hero) hero.IsStealthed = false;
        Raise(new StealthLost(character.Id));
    }

    #endregion

    #region Cards

    /// <summary>
    /// Draws the top card and resolves the draw (Advanced rulebook, Drawing a Card): the card enters
    /// the hand, "whenever you draw" triggers resolve, then the card's own effect when drawn.
    /// From patch 12.2, Casts When Drawn also replaces the cast card. An empty deck deals fatigue damage.
    /// A full hand burns the card: it isn't drawn and its effect doesn't happen.
    /// Returns the original draw if it reached the hand, even when a replacement was drawn.
    /// </summary>
    public Card? DrawCard(Player player, bool discardAtTurnEnd = false)
    {
        discardAtTurnEnd |= EffectSources.TryPeek(out var context)
            && context.Source is Card { Definition.CastWhenDrawn: true, DiscardAtTurnEndOf: not null };
        var (drawn, drawReplacement) = DrawTopCard(player, discardAtTurnEnd);
        FinishDraw(player, drawn, drawReplacement, discardAtTurnEnd);
        return drawn;
    }

    private void FinishDraw(Player player, Card? drawn, bool drawReplacement, bool discardAtTurnEnd)
    {
        // Keep new copies out of the entire replacement chain, including consecutive Bloods.
        List<Card>? pending = null;
        while (true)
        {
            if (drawn is { ShuffleCopiesAfterDraw: > 0 })
                (pending ??= new()).Add(drawn);
            if (!drawReplacement) break;
            (drawn, drawReplacement) = DrawTopCard(player, discardAtTurnEnd);
        }
        if (pending is null) return;
        foreach (var source in pending)
            for (var i = 0; i < source.ShuffleCopiesAfterDraw; i++)
                ShuffleIntoDeck(player, source.Definition);
    }

    private (Card? Drawn, bool DrawReplacement) DrawTopCard(Player player, bool discardAtTurnEnd = false)
    {
        if (player.Deck.Count == 0)
        {
            player.Fatigue++;
            Raise(new FatigueDamage(player.Index, player.Fatigue));
            Step(() => DealDamage(null, player.Hero, player.Fatigue));
            return (null, false);
        }

        var card = player.Deck[0];
        player.Deck.RemoveAt(0);
        return ResolveDraw(player, card, castWhenDrawn: true, discardAtTurnEnd);
    }

    private (Card? Drawn, bool DrawReplacement) ResolveDraw(Player player, Card card, bool castWhenDrawn, bool discardAtTurnEnd = false)
    {
        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, card.Definition.Id));
            return (null, false);
        }

        if (discardAtTurnEnd) card.DiscardAtTurnEndOf = player.Index;
        player.Hand.Add(card);
        Raise(new CardDrawn(player.Index, card.Id, card.Definition.Id));
        card = Identify(card);
        if (Phase != GamePhase.Playing)
            return (card, false);

        if (Turn > 0)
            Step(() => Fire(TriggerEvent.CardDrawn, card));

        if (!castWhenDrawn || !card.Definition.CastWhenDrawn || !player.Hand.Contains(card))
            return (card, false);

        player.Hand.Remove(card);
        Raise(new CardCastWhenDrawn(player.Index, card.Id, card.Definition.Id));
        PrepareSpell(card);
        player.SpellsCastThisTurn++;
        Step(() => RunEffects(card.Definition.OnPlay, new EffectContext(this, player, card, Target: null)));
        RepeatSpell(card, card.Definition, null);
        return (card, Rules.CastsWhenDrawnDrawsNext && Phase == GamePhase.Playing);
    }

    /// <summary>Creates a new card in hand (The Coin, generated cards). Lost if the hand is full.</summary>
    public Card? AddToHand(Player player, CardDefinition definition, string? createdBy = null)
    {
        var card = Register(new Card(NextId(), definition, player) { CreatedBy = createdBy ?? CurrentEffectCardId() });

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardAddedToHand(player.Index, card.Id, definition.Id));
        return Identify(card);
    }

    public Card? DiscardRandomCard(Player player)
    {
        if (player.Hand.Count == 0)
            return null;

        var card = Rng.Pick(player.Hand);
        DiscardCard(card);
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
    public Minion? Summon(Player player, CardDefinition definition, int? position = null) =>
        SummonPrepared(player, definition, position, null);

    internal Minion? SummonPrepared(Player player, CardDefinition definition, int? position, Action<Minion>? prepare)
    {
        if (player.IsBoardFull)
            return null;

        var card = Register(new Card(NextId(), definition, player));
        var boardPosition = Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count);
        return SummonFromCard(card, boardPosition, prepare: prepare);
    }

    /// <param name="fireSummoned">
    /// False when a minion is played from hand: "after you summon" triggers fire only after its battlecry.
    /// </param>
    private Minion SummonFromCard(Card card, int position, bool fireSummoned = true,
        IReadOnlyList<MagneticUpgrade>? magneticUpgrades = null, Action<Minion>? prepare = null)
    {
        var player = card.Owner;
        // The minion keeps the card's id, so "card 12" becomes "minion 12".
        var minion = Register(new Minion(card.Id, player, card.Definition, NextOrder()));
        minion.BuffAttack = card.BuffAttack;
        minion.BuffHealth = card.BuffHealth;
        minion.Keywords |= card.ExtraKeywords;
        minion.BonusSpellDamage = card.RetainedSpellDamage;
        if (card.RetainedTriggers is { } triggers)
            foreach (var (trigger, owner) in triggers)
                minion.ExtraTriggers.Add((trigger, owner, NextOrder()));
        minion.Enchantments.AddRange(card.Enchantments.Select(e => e.Copy()));
        // Deathrattles the card got in hand enter play with it, after it.
        foreach (var deathrattle in card.ExtraDeathrattles)
            minion.ExtraDeathrattles.Add((deathrattle, NextOrder()));
        if (magneticUpgrades is not null)
            foreach (var upgrade in magneticUpgrades)
                ApplyMagneticUpgrade(minion, upgrade);
        minion.IsDormant = card.Definition.StartsDormant;
        prepare?.Invoke(minion);
        if (player.MinionsAreFiveFive)
        {
            // Crystal Core.
            minion.BaseAttack = 5;
            minion.BaseMaxHealth = 5;
            minion.BuffAttack = 0;
            minion.BuffHealth = 0;
        }
        else if (player.MinionsAreFourFour)
        {
            // Crystal Core (nerfed).
            minion.BaseAttack = 4;
            minion.BaseMaxHealth = 4;
            minion.BuffAttack = 0;
            minion.BuffHealth = 0;
        }

        if (card.DestroyMinionAtTurnEnd)
            DoomAtTurnEnd(minion, player);
        minion.SummonedThisTurn = true;
        player.Board.Insert(position, minion);
        minion.SummonStats = (minion.Attack, minion.Health); // before board auras (V15)
        _summonEvents.Add(minion);
        player.MinionsSummonedThisGame.Add(card.Definition);
        LastSummoned = minion;
        Raise(new MinionSummoned(player.Index, minion.Id, card.Definition.Id, position));

        // Summoning updates the auras (Advanced rulebook, Rule 4b); a played minion gets and gives
        // its auras only when the On Play phase ends, before the Battlecry (Hobgoblin + Dire Wolf Alpha).
        if (fireSummoned)
        {
            RefreshAuras();
            Fire(TriggerEvent.MinionSummoned, minion);
        }
        return minion;
    }

    #endregion

    /// <summary>Replaces a minion with a new one (no deathrattle, buffs are lost).</summary>
    public Minion Transform(Minion minion, CardDefinition into)
    {
        var player = minion.Controller;
        var position = player.Board.IndexOf(minion);
        var card = Register(new Card(NextId(), into, player));
        var replacement = Register(new Minion(card.Id, player, into, NextOrder()));
        replacement.SummonedThisTurn = minion.SummonedThisTurn;
        replacement.IsSummoningSick = true;

        player.Board[position] = replacement;
        _transformedInto[minion] = replacement;
        Raise(new MinionTransformed(player.Index, minion.Id, replacement.Id, into.Id));
        return replacement;
    }

    /// <summary>
    /// The minion becomes an exact copy of another one: card, buffs, damage and keywords
    /// (Faceless Manipulator). It stays where it is and the new form has summoning sickness.
    /// </summary>
    public Minion BecomeCopy(Minion minion, Minion original)
    {
        var copy = Transform(minion, original.Definition);
        copy.MagneticUpgrades.AddRange(original.MagneticUpgrades.Select(u => u.Copy()));
        copy.CopyEnchantmentsFrom(original);
        copy.BaseAttack = original.BaseAttack; copy.BaseMaxHealth = original.BaseMaxHealth;
        copy.ChosenMinionId = original.ChosenMinionId; copy.ChosenCurseId = original.ChosenCurseId;
        copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
        copy.BonusSpellDamage = original.BonusSpellDamage;
        copy.TemporaryAttack = original.TemporaryAttack;
        copy.Remembered.AddRange(original.Remembered);
        copy.RememberedOwners.AddRange(original.RememberedOwners);
        foreach (var (trigger, owner, _) in original.ExtraTriggers) copy.ExtraTriggers.Add((trigger, owner, NextOrder()));
        copy.BuffAttack = original.BuffAttack;
        copy.BuffHealth = original.BuffHealth;
        copy.Damage = original.Damage;
        copy.Keywords = original.Keywords;
        copy.IsSilenced = original.IsSilenced;
        copy.SpellsCastOnThis.AddRange(original.SpellsCastOnThis);
        return copy;
    }

    /// <summary>Runs a living minion's deathrattle (Spiritsinger Umbra); summons go to its right.</summary>
    public void TriggerDeathrattle(Minion minion)
    {
        var index = minion.Controller.Board.IndexOf(minion);
        for (var i = 0; i < (HasFlag(minion.Controller, PlayerFlag.DoubleDeathrattles) ? 2 : 1); i++)
            Enqueue("deathrattle", minion, minion.Controller, minion.Deathrattle, minion,
                position: index >= 0 ? index + 1 : null, requiresSourceInPlay: index >= 0);
    }

    /// <summary>The minion that took this one's place if it was transformed, or the minion itself.</summary>
    private Minion LastSummonedFrom(Minion minion) =>
        _transformedInto.TryGetValue(minion, out var replacement) ? LastSummonedFrom(replacement) : minion;

    private readonly Dictionary<Minion, Minion> _transformedInto = new();

    private readonly Dictionary<Card, Card> _handTransformedInto = new();

    /// <summary>The card in hand that this card became, if it transformed while in hand; null if it left the hand.</summary>
    internal Card? CurrentInHand(Card card)
    {
        for (var i = 0; i < 100; i++)
        {
            if (card.Owner.Hand.Contains(card))
                return card;
            if (!_handTransformedInto.TryGetValue(card, out var next))
                return null;
            card = next;
        }

        return null;
    }

    /// <summary>The minion summoned most recently, for the "lastSummoned" selector.</summary>
    internal Minion? LastSummoned { get; private set; }

    /// <summary>
    /// Summons the player's next Jade Golem: 1/1, then 2/2, and so on up to 30/30. Uses the
    /// token of that size from the "jadeGolems" card group (1/1 first) when it's loaded;
    /// otherwise the 1/1 with the size's stats.
    /// </summary>
    public Minion? SummonJadeGolem(Player player, int? position = null)
    {
        player.JadeGolems = Math.Min(player.JadeGolems + 1, 30);
        var size = player.JadeGolems;
        var golems = Cards.Group(CardGroups.JadeGolems);
        if (size <= golems.Count && Cards.TryGet(golems[size - 1], out var golem))
            return Summon(player, golem, position);
        if (golems.Count == 0 || !Cards.TryGet(golems[0], out var smallest))
            return null;

        var minion = Summon(player, smallest, position);
        if (minion is not null)
        {
            minion.BaseAttack = size;
            minion.BaseMaxHealth = size;
        }

        return minion;
    }

    /// <summary>Puts a spell into the counter state (Counterspell).</summary>
    public void Counter(Card spell)
    {
        if (spell.IsCountered)
            return;

        spell.IsCountered = true;
        Raise(new SpellCountered(spell.Owner.Index, spell.Id, spell.Definition.Id));
    }

    public void GiveImmune(Character character) => character.IsImmune = true;

    /// <summary>Puts a Secret from the deck straight into play (Glacial Mysteries, Professor Putricide).</summary>
    public void PutSecretFromDeck(Card secret)
    {
        var player = secret.Owner;
        if (!player.Deck.Remove(secret))
            return;

        secret.Order = NextOrder();
        player.Secrets.Add(secret);
        player.SecretsPlayedThisGame++;
        Raise(new SecretPlayed(player.Index, secret.Id));
    }

    /// <summary>Puts a new copy of a Secret into play (Professor Putricide's random Hunter Secret).</summary>
    public void PutSecret(Player player, CardDefinition definition)
    {
        if (player.Secrets.Count >= Player.MaxSecrets || player.Secrets.Any(s => s.Definition.Id == definition.Id))
            return;

        var card = Register(new Card(NextId(), definition, player));
        card.Order = NextOrder();
        player.Secrets.Add(card);
        Raise(new SecretPlayed(player.Index, card.Id));
    }

    public void UnlockOverload(Player player)
    {
        player.Mana += player.LockedMana;
        player.LockedMana = 0;
        player.Overload = 0;
    }

    /// <summary>Draws a specific card from the deck (Discover from your deck).</summary>
    public void DrawSpecific(Player player, Card card)
    {
        if (!player.Deck.Remove(card))
            return;
        player.Deck.Insert(0, card);
        DrawCard(player);
    }

    /// <summary>Ice Block: secrets listening to "fatalDamage" resolve right away, before the damage.</summary>
    private void RunFatalDamageSecrets(Hero hero)
    {
        var owner = hero.Controller;
        if (CurrentPlayer == owner)
            return;

        foreach (var secret in owner.Secrets.ToList())
        {
            var trigger = secret.Definition.Triggers.FirstOrDefault(t => t.Event == TriggerEvent.FatalDamage);
            if (trigger is null || !owner.Secrets.Contains(secret))
                continue;

            RevealSecret(secret);
            RunEffects(trigger.Effects, new EffectContext(this, owner, secret, Target: null) { EventSubject = hero });
            if (hero.IsImmune)
                return;
        }
    }

    internal void RevealSecret(Card secret)
    {
        secret.Owner.Secrets.Remove(secret);
        Raise(new SecretRevealed(secret.Owner.Index, secret.Id, secret.Definition.Id) { CreatedBy = secret.CreatedBy });
        Fire(TriggerEvent.SecretRevealed, secret);
    }

    /// <summary>Replaces a card in hand with another card in the same place (a Spellstone upgrading).</summary>
    public Card? TransformInHand(Card card, CardDefinition into, Card? copyFrom = null, bool preserveProperties = true)
    {
        var player = card.Owner;
        var index = player.Hand.IndexOf(card);
        if (index < 0)
            return null;

        var replacement = Register(new Card(NextId(), into, player) { CreatedBy = card.CreatedBy });
        if (preserveProperties)
            CopyCardProperties(copyFrom ?? card, replacement);
        if (copyFrom is not null)
            replacement.StartedInDeck = card.StartedInDeck;
        player.Hand[index] = replacement;
        _handTransformedInto[card] = replacement;
        Raise(new CardTransformedInHand(player.Index, card.Id, replacement.Id, into.Id));
        return replacement;
    }

    /// <summary>Returns a minion to its owner's hand as a fresh card (destroyed if the hand is full).</summary>
    public Card? ReturnToHand(Minion minion)
    {
        var player = minion.Controller;
        if (!player.Board.Remove(minion))
            return null;

        Raise(new MinionReturnedToHand(player.Index, minion.Id, minion.Definition.Id));
        var card = AddToHand(player, minion.Definition);
        return card;
    }

    /// <summary>A minion attacks outside the normal rules: no attack is used up, no taunt check.</summary>
    public void ForceAttack(Minion attacker, Character defender, bool deferDeaths = false)
    {
        if (!IsInPlay(attacker) || attacker.IsMortallyWounded || !IsInPlay(defender) || defender.IsMortallyWounded)
            return;
        var previousAttack = CurrentAttack;
        var previousSequence = _sequenceStart;
        var previousHand = _handAtSequenceStart;
        StartSequence();
        try
        {
            if (attacker.HasStealth) RemoveStealth(attacker);
            Raise(new AttackDeclared(attacker.Id, defender.Id));
            CurrentAttack = (attacker, defender);
            Step(() =>
            {
                for (var i = 0; i < MaxRedirects; i++)
                {
                    var proposed = CurrentAttack.Value.Defender;
                    Step(() => FireTogether((TriggerEvent.ProposedAttack, attacker, proposed),
                        (TriggerEvent.ProposedAttacked, proposed, attacker)));
                    if (CurrentAttack.Value.Defender == proposed) break;
                }
                var final = CurrentAttack.Value.Defender;
                Step(() => FireTogether((TriggerEvent.Attack, attacker, final), (TriggerEvent.Attacked, final, attacker)));
            });
            defender = CurrentAttack.Value.Defender;
            if (!deferDeaths) EndOfPhase();
            if (!IsInPlay(attacker) || !IsInPlay(defender) || attacker.IsMortallyWounded || defender.IsMortallyWounded) return;
            var damageToDefender = attacker.Attack;
            var damageToAttacker = defender is Hero ? 0 : defender.Attack;
            Step(() =>
            {
                DealDamage(attacker, defender, damageToDefender);
                DealDamage(defender, attacker, damageToAttacker);
            }, keepOrder: true);
            CurrentAttack = (attacker, defender);
            Step(() => FireAfter(TriggerEvent.AfterAttack, attacker));
            if (!deferDeaths) EndOfPhase();
        }
        finally
        {
            CurrentAttack = previousAttack;
            _sequenceStart = previousSequence;
            _handAtSequenceStart = previousHand;
        }
    }

    public void DestroySecrets(Player player)
    {
        foreach (var secret in player.Secrets.ToList())
        {
            player.Secrets.Remove(secret);
            Raise(new SecretDestroyed(player.Index, secret.Id, secret.Definition.Id));
        }
    }

    /// <summary>Summons an exact copy of a minion (buffs, damage, keywords) next to it.</summary>
    public Minion? SummonCopy(Minion original, int? position = null)
    {
        var player = original.Controller;
        var index = player.Board.IndexOf(original);
        var copy = Summon(player, original.Definition, position ?? (index >= 0 ? index + 1 : null));
        if (copy is null)
            return null;

        copy.MagneticUpgrades.AddRange(original.MagneticUpgrades.Select(u => u.Copy()));
        copy.CopyEnchantmentsFrom(original);
        copy.BaseAttack = original.BaseAttack; copy.BaseMaxHealth = original.BaseMaxHealth;
        copy.ChosenMinionId = original.ChosenMinionId; copy.ChosenCurseId = original.ChosenCurseId;
        copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
        copy.BonusSpellDamage = original.BonusSpellDamage;
        copy.TemporaryAttack = original.TemporaryAttack;
        copy.Remembered.AddRange(original.Remembered);
        copy.RememberedOwners.AddRange(original.RememberedOwners);
        foreach (var (trigger, owner, _) in original.ExtraTriggers) copy.ExtraTriggers.Add((trigger, owner, NextOrder()));
        copy.BuffAttack = original.BuffAttack;
        copy.BuffHealth = original.BuffHealth;
        copy.Damage = original.Damage;
        copy.Keywords = original.Keywords;
        copy.IsSilenced = original.IsSilenced;
        copy.SpellsCastOnThis.AddRange(original.SpellsCastOnThis);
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
            .Where(c => c.Quest is null) // Quests are never Discovered or generated, like in the game
            .Where(c => Format is null || Format.Allows(c))
            .Where(c => filter is null || filter.Matches(c))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>Draws a random card matching the filter from the deck. Nothing happens if there is none.</summary>
    public Card? DrawMatching(Player player, Filter filter, bool lowestCost = false)
    {
        var matching = player.Deck.Where(c => filter.Matches(c.Definition)).ToList();
        if (matching.Count == 0)
            return null;

        if (lowestCost)
        {
            // Deck costs include individual modifications, not auras that apply to cards in hand.
            var minimum = matching.Min(c => Math.Max(0, c.Cost + c.CostChange));
            matching = matching.Where(c => Math.Max(0, c.Cost + c.CostChange) == minimum).ToList();
        }
        var card = Rng.Pick(matching);
        player.Deck.Remove(card);
        var (drawn, drawReplacement) = ResolveDraw(player, card, castWhenDrawn: Rules.CastsWhenDrawnDrawsNext);
        // Preserve the discard policy of a nested draw (e.g. a spell drawn by The Soularium).
        var discardReplacement = EffectSources.TryPeek(out var context)
            && context.Source is Card { Definition.CastWhenDrawn: true, DiscardAtTurnEndOf: not null };
        FinishDraw(player, drawn, drawReplacement, discardReplacement);
        return drawn;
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
    public void ShuffleIntoDeck(Player player, CardDefinition definition) => ShuffleCardIntoDeck(player, definition);

    /// <summary>Shuffles a new card into the deck and returns it (to give it bonuses, like Kingsbane).</summary>
    public Card ShuffleCardIntoDeck(Player player, CardDefinition definition) => ShuffleCardIntoDeck(player, definition, true);

    // Elekk's additional copies are shuffles for the event log, but cannot trigger more copies.
    internal Card ShuffleCardIntoDeck(Player player, CardDefinition definition, bool triggerShuffle)
    {
        var card = Register(new Card(NextId(), definition, player) { CreatedBy = CurrentEffectCardId() });
        player.Deck.Insert(Rng.Next(player.Deck.Count + 1), card);
        Raise(new CardShuffledIntoDeck(player.Index, card.Id, definition.Id));
        if (triggerShuffle)
            Fire(TriggerEvent.CardShuffled, card, EffectSources.TryPeek(out var context) ? context.Controller.Hero : player.Hero);
        return card;
    }

    /// <summary>Gains mana crystals; filled crystals also restore spent mana at the crystal cap.</summary>
    public void GainManaCrystals(Player player, int amount, bool empty)
    {
        if (amount <= 0)
            return;

        var gained = Math.Min(amount, Player.MaxManaCrystals - player.MaxMana);
        var before = player.Mana;
        player.MaxMana += gained;
        if (!empty)
            player.Mana = Math.Min(player.Mana + amount, Player.MaxManaCrystals);
        if (gained > 0)
            Raise(new ManaCrystalsGained(player.Index, gained, empty));

        // New crystals account for part of the available mana; report only the additional refill.
        var restored = player.Mana - before - (empty ? 0 : gained);
        if (restored > 0)
            Raise(new ManaGained(player.Index, restored));
    }

    #region Heroes

    /// <summary>
    /// Replaces the player's hero with a hero card: new portrait and hero power.
    /// A played hero card (Death Knight) keeps the current health and adds its armor;
    /// with <paramref name="setHealth"/> (Lord Jaraxxus) health becomes the card's.
    /// </summary>
    /// <param name="replaceHeroPower">
    /// False when a Hero card is played: its Hero Power comes after its Battlecry.
    /// </param>
    public void ReplaceHero(Player player, CardDefinition heroCard, bool setHealth, bool replaceHeroPower = true)
    {
        var hero = player.Hero;
        hero.Definition = heroCard;
        hero.Order = NextOrder();
        if (setHealth)
        {
            hero.BaseMaxHealth = heroCard.Health;
            hero.BuffHealth = 0;
            hero.Damage = 0;
        }

        if (replaceHeroPower && heroCard.HeroPowerId is { } heroPowerId && Cards.TryGet(heroPowerId, out var heroPower))
        {
            player.HeroPower = heroPower;
            player.CurrentHeroPowerCost = null;
            player.HeroPowerOrder = NextOrder();
            player.HeroPowerUsedThisTurn = false;
        }

        Raise(new HeroReplaced(player.Index, hero.Id, heroCard.Id, player.HeroPower.Id));
        GainArmor(player, heroCard.Armor);
    }

    /// <summary>Takes a minion off the board without killing it: no deathrattle, no death triggers.</summary>
    public void RemoveFromBoard(Minion minion)
    {
        if (!minion.Controller.Board.Remove(minion))
            return;

        Raise(new MinionRemoved(minion.Controller.Index, minion.Id));
    }

    /// <summary>
    /// Summons minions that died or were discarded this game. With <paramref name="random"/>
    /// that many are picked at random; without it, all of them in order (Bloodreaver Gul'dan).
    /// </summary>
    /// <param name="distinct">Never the same card twice (Diamond Spellstone: "different minions").</param>
    public List<Minion> Resurrect(Player player, IEnumerable<CardDefinition> pool, Filter? filter, int? random,
        bool distinct = false)
    {
        var candidates = pool
            .Where(c => c.Type == CardType.Minion && (filter is null || filter.Matches(c)))
            .ToList();
        var summoned = new List<Minion>();

        if (random is { } count)
        {
            for (var i = 0; i < count && candidates.Count > 0 && !player.IsBoardFull; i++)
            {
                var pick = Rng.Pick(candidates);
                // Each dead minion comes back once (Twilight's Call: two different minions);
                // Distinct also skips other copies of the same card.
                if (distinct)
                    candidates.RemoveAll(c => c == pick);
                else
                    candidates.Remove(pick);
                if (Summon(player, pick) is { } minion)
                    summoned.Add(minion);
            }

            return summoned;
        }

        foreach (var card in distinct ? candidates.Distinct().ToList() : candidates)
        {
            if (player.IsBoardFull)
                break;
            if (Summon(player, card) is { } minion)
                summoned.Add(minion);
        }

        return summoned;
    }

    #endregion

    #region Control and mana

    /// <summary>
    /// Moves a minion to the other side (Mind Control). Destroyed if that board is full.
    /// With <paramref name="untilEndOfTurn"/> it can attack right away and goes back at the end of the turn (Shadow Madness).
    /// </summary>
    public void ChangeControl(Minion minion, Player newController, bool untilEndOfTurn = false)
    {
        var oldController = minion.Controller;
        if (oldController == newController || !oldController.Board.Contains(minion))
            return;

        if (newController.IsBoardFull)
        {
            Destroy(minion);
            return;
        }

        oldController.Board.Remove(minion);
        minion.Controller = newController;
        minion.Order = NextOrder();
        newController.Board.Add(minion);
        minion.IsSummoningSick = !untilEndOfTurn;
        minion.AttacksThisTurn = 0;
        minion.ReturnAtTurnEndTo = untilEndOfTurn ? oldController : null;
        Raise(new MinionControlChanged(minion.Id, newController.Index));
    }

    public void DestroyManaCrystals(Player player, int amount)
    {
        var destroyed = Math.Min(amount, player.MaxMana);
        if (destroyed <= 0)
            return;

        player.MaxMana -= destroyed;
        player.Mana = Math.Min(player.Mana, player.MaxMana);
        Raise(new ManaCrystalsDestroyed(player.Index, destroyed));
    }

    /// <summary>Destroys cards from the top of the deck (Gnomeferatu).</summary>
    public void Mill(Player player, int count)
    {
        for (var i = 0; i < count && player.Deck.Count > 0; i++)
        {
            var card = player.Deck[0];
            player.Deck.RemoveAt(0);
            Raise(new CardBurned(player.Index, card.Id, card.Definition.Id));
        }
    }

    /// <summary>Summons a random matching minion from the player's hand (Skull of the Man'ari).</summary>
    public Minion? SummonFromHand(Player player, Filter? filter)
    {
        if (player.IsBoardFull)
            return null;

        var candidates = player.Hand
            .Where(c => c.Definition.Type == CardType.Minion && (filter is null || filter.Matches(c.Definition)))
            .ToList();
        if (candidates.Count == 0)
            return null;

        return SummonFromHand(Rng.Pick(candidates));
    }

    internal Minion? SummonFromHand(Card card)
    {
        var player = card.Owner;
        if (player.IsBoardFull || card.Definition.Type != CardType.Minion || !player.Hand.Remove(card))
            return null;
        return SummonFromCard(card, player.Board.Count);
    }

    #endregion

    #region Weapons

    /// <summary>Changes the player's weapon attack/durability; at 0 durability it breaks when the phase ends.</summary>
    public void BuffWeapon(Player player, int attack, int durability)
    {
        if (player.Weapon is not { } weapon)
            return;

        weapon.Attack = Math.Max(0, weapon.Attack + attack);
        weapon.Durability += durability;
        if (attack != 0 || durability > 0)
            Enchant(weapon.Enchantments, attack, Math.Max(0, durability));
        Raise(new WeaponChanged(weapon.Id, weapon.Attack, weapon.Durability));
    }

    public void GiveWeaponKeywords(Weapon weapon, Keyword keywords, bool thisTurn = false)
    {
        if (thisTurn)
            weapon.TemporaryWeaponKeywords |= keywords;
        else
            weapon.ExtraKeywords |= keywords;
        Enchant(weapon.Enchantments, keywords: keywords, thisTurn: thisTurn);
    }

    /// <summary>Equips a new weapon, destroying the old one.</summary>
    public Weapon EquipWeapon(Player player, CardDefinition definition) =>
        EquipWeapon(Register(new Card(NextId(), definition, player)));

    private Weapon EquipWeapon(Card card)
    {
        var weapon = CreateWeapon(card);
        Equip(weapon);
        return weapon;
    }

    /// <summary>The weapon a card becomes, not equipped yet (its Battlecry comes first).</summary>
    private Weapon CreateWeapon(Card card)
    {
        // Like minions, the weapon keeps the card's id.
        var weapon = Register(new Weapon(card.Id, card.Owner, card.Definition));
        weapon.Order = NextOrder();
        weapon.Attack += card.BuffAttack;
        weapon.Durability += card.BuffHealth;
        weapon.ExtraKeywords = card.ExtraKeywords;
        weapon.TemporaryWeaponKeywords = card.TemporaryWeaponKeywords;
        weapon.Enchantments.AddRange(card.Enchantments.Select(e => e.Copy()));
        return weapon;
    }

    /// <summary>
    /// Equips the weapon ("when you equip" triggers), then destroys the old one: its Deathrattle
    /// resolves after (Advanced rulebook, Playing a weapon).
    /// </summary>
    private void Equip(Weapon weapon)
    {
        var player = weapon.Owner;
        var old = player.Weapon;
        player.Weapon = weapon;
        Raise(new WeaponEquipped(player.Index, weapon.Id, weapon.Definition.Id));
        Fire(TriggerEvent.WeaponEquipped, weapon);
        if (old is null)
            return;
        if (Rules.ReplacedWeaponDeathrattleWithDeaths)
            _replacedWeapons.Add(old);
        else
            DestroyWeapon(old);
    }

    private void LoseDurability(Weapon weapon, Character? defender = null)
    {
        var owner = weapon.Owner;
        if (CurrentPlayer == owner && HasFlag(owner, PlayerFlag.WeaponKeepsDurability))
            return;

        // Gorehowl: attacking a minion costs attack instead.
        if (weapon.Definition.LoseAttackVsMinions && defender is Minion)
        {
            weapon.Attack = Math.Max(0, weapon.Attack - 1);
            Raise(new WeaponChanged(weapon.Id, weapon.Attack, weapon.Durability));
            if (weapon.Attack <= 0)
                weapon.IsPendingDestroy = true;
            return;
        }

        // At 0 durability the weapon breaks in the Death Creation Step, so its triggers still
        // work for the rest of the phase (Ice Breaker).
        weapon.Durability--;
        Raise(new WeaponDurabilityLost(weapon.Id, weapon.Durability));
    }

    /// <summary>
    /// "Destroy the weapon": it's pending destroy and breaks in the Death Creation Step, with its
    /// Deathrattle in the death phase (patch 9.0, rules.md V7).
    /// </summary>
    public void DestroyWeapon(Player player)
    {
        if (player.Weapon is { } weapon)
            weapon.IsPendingDestroy = true;
    }

    /// <summary>The weapon leaves at once without breaking, so no Deathrattle (Doomerang).</summary>
    public void RemoveWeapon(Player player)
    {
        if (player.Weapon is { } weapon)
            DestroyWeapon(weapon, triggerDeathrattle: false);
    }

    /// <summary>Takes the weapon away right now: equipped over (Equipping phase) or returned (Doomerang).</summary>
    private void DestroyWeapon(Weapon weapon, bool triggerDeathrattle = true)
    {
        var player = weapon.Owner;
        if (player.Weapon == weapon)
            player.Weapon = null;
        player.DestroyedWeapons.Add(weapon.Definition);
        Raise(new WeaponDestroyed(player.Index, weapon.Id, weapon.Definition.Id));
        if (triggerDeathrattle)
            Enqueue("deathrattle", weapon, player, weapon.Definition.Deathrattle, weapon, position: null);
        Fire(TriggerEvent.WeaponDestroyed, weapon);
    }

    #endregion

    private Keyword KeywordsOf(Entity? source) => source switch
    {
        Minion minion => minion.AllKeywords,
        Hero hero => hero.Controller.Weapon?.Keywords ?? Keyword.None,
        Weapon weapon => weapon.Keywords,
        Card card => card.Definition.Keywords | card.ExtraKeywords
            | (card.Definition.Type == CardType.Spell && !card.SuppressSpellLifesteal
                && HasFlag(card.Owner, PlayerFlag.SpellLifesteal) ? Keyword.Lifesteal : Keyword.None),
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
