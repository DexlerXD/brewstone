using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Entities;

/// <summary>
/// Anything in the game with an id: cards, minions, heroes, weapons.
/// Ids are unique within one game and are what clients refer to
/// when they send actions ("attack 7 with 12").
/// </summary>
public abstract class Entity
{
    public int Id { get; }

    /// <summary>
    /// Order of play: when the entity last entered play (bigger is newer), from one counter for
    /// everything in play: minions, heroes, weapons, Secrets, Quests. Simultaneous triggers and
    /// deaths resolve oldest first. 0 for cards that never were in play.
    /// </summary>
    public long Order { get; internal set; }

    protected Entity(int id)
    {
        Id = id;
    }
}

/// <summary>
/// A card in a deck or in a hand. When a minion card is played,
/// the minion keeps the card's id, like in Hearthstone.
/// </summary>
public sealed class Card : Entity
{
    public CardDefinition Definition { get; }

    public Player Owner { get; private set; }

    /// <summary>Printed cost. The current cost (with modifiers) is <see cref="Game.GetCost"/>.</summary>
    public int Cost => Definition.Cost;

    /// <summary>Progress towards an upgrade in hand (Diamond Spellstone: spells cast).</summary>
    public int Progress { get; internal set; }

    /// <summary>Change to the cost of this one card (Corridor Creeper, Nerubian Prophet).</summary>
    public int CostChange { get; internal set; }

    /// <summary>The card whose effect made this one (Discover, "add to your hand"); null for deck cards.</summary>
    public string? CreatedBy { get; init; }

    /// <summary>What effects changed on this card in hand, by card (the minion keeps them).</summary>
    public List<Enchantment> Enchantments { get; } = new();

    /// <summary>Keywords a weapon card keeps (Kingsbane shuffled back with its poisons).</summary>
    public Keyword ExtraKeywords { get; internal set; }
    internal Keyword TemporaryWeaponKeywords { get; set; }

    /// <summary>Stat bonuses the card got in hand (Grimestreet Outfitter); the minion keeps them.</summary>
    public int BuffAttack { get; internal set; }

    public int BuffHealth { get; internal set; }

    /// <summary>Set by Counterspell: the spell is cast but does nothing.</summary>
    public bool IsCountered { get; internal set; }

    /// <summary>Keywords at commitment to a hand play, including transient hand auras.</summary>
    internal Keyword? KeywordsWhenPlayed { get; set; }

    /// <summary>The card occupied the rightmost hand slot when its hand play was committed.</summary>
    internal bool WasRightmostWhenPlayed { get; set; }
    internal int ShuffleCopiesAfterDraw { get; set; }
    internal int SpellDamageBonus { get; set; }
    internal bool CastsTwice { get; set; }
    internal bool SuppressSpellLifesteal { get; set; }
    internal bool CopiesLastMinionPlayed { get; set; }
    internal CardDefinition? LastMinionCopyTemplate { get; set; }
    internal int? DiscardAtTurnEndOf { get; set; }
    internal bool DestroyMinionAtTurnEnd { get; set; }

    /// <summary>For a spell: the character it was cast on (Voraxx, The Last Kaleidosaur, Spellbender).</summary>
    public Character? CastOn { get; internal set; }

    /// <summary>The card was in its owner's deck when the game began (Open the Waygate, Leyline Manipulator).</summary>
    public bool StartedInDeck { get; internal set; }

    /// <summary>Deathrattles the card will give its minion (Val'anyr: "when it dies, reequip this").</summary>
    public List<IReadOnlyList<Cards.Effects.EffectSpec>> ExtraDeathrattles { get; } = new();

    // Enchantments carried from the battlefield back into the deck by Immortal Prelate.
    internal int RetainedSpellDamage { get; set; }
    internal List<(TriggerSpec Trigger, Player Owner)>? RetainedTriggers { get; set; }

    /// <summary>Shadow Reflection: becomes a copy of each card its owner plays (and keeps doing so).</summary>
    public bool ReflectsPlays { get; internal set; }
    public bool MimicsEnemyHand { get; internal set; }

    /// <summary>Counters for scripts (The Caverns Below: minions played per name).</summary>
    internal Dictionary<string, int> Counts { get; } = new();

    /// <summary>The card leaves the hand at the end of the turn (Unstable Evolution's copy, Shadow Reflection).</summary>
    public bool ExpiresAtTurnEnd { get; internal set; }

    /// <summary>Keeps turning into a random card like this at the start of its owner's turns (Shifter Zerus).</summary>
    public Cards.Effects.Filter? ShiftsInto { get; internal set; }

    internal Card(int id, CardDefinition definition, Player owner) : base(id)
    {
        Definition = definition;
        Owner = owner;
    }

    /// <summary>The card now belongs to another player (King Togwaggle swapped the decks).</summary>
    internal Card MoveTo(Player owner)
    {
        Owner = owner;
        return this;
    }

    public override string ToString() => $"#{Id} {Definition}";
}

/// <summary>
/// Something that has attack and health and can be damaged: a hero or a minion.
/// Stats are built from layers: base (printed) + buffs + auras (+ this turn only attack).
/// </summary>
public abstract class Character : Entity
{
    public Player Controller { get; internal set; }

    private bool _immuneThisTurn;
    public bool IsImmune
    {
        get => _immuneThisTurn || (this is Hero && Controller.HeroImmuneUntilNextTurn)
            || (this is Minion { SummonedThisTurn: true } m
                && Controller.AuraFlags[(int)PlayerFlag.NewlySummonedRushImmune] > 0 && m.HasKeyword(Keyword.Rush));
        internal set => _immuneThisTurn = value;
    }

    public int BaseAttack { get; internal set; }

    public int BaseMaxHealth { get; internal set; }

    /// <summary>Permanent bonuses from buffs (removed by Silence).</summary>
    public int BuffAttack { get; internal set; }

    public int BuffHealth { get; internal set; }

    /// <summary>Bonuses from auras of other minions, recalculated by the game.</summary>
    public int AuraAttack { get; internal set; }

    public int AuraHealth { get; internal set; }

    /// <summary>Attack bonus that lasts until the end of the turn.</summary>
    public int TemporaryAttack { get; internal set; }

    /// <summary>What effects changed on this character, by card (for showing; Silence clears it).</summary>
    public List<Enchantment> Enchantments { get; } = new();

    /// <summary>What auras give it right now, recalculated with the auras.</summary>
    public IReadOnlyList<Enchantment> AuraEnchantments { get; internal set; } = Array.Empty<Enchantment>();

    public virtual int Attack => Math.Max(0, BaseAttack + BuffAttack + AuraAttack + TemporaryAttack);

    public int MaxHealth => BaseMaxHealth + BuffHealth + AuraHealth;

    public int Damage { get; internal set; }

    public int Health => MaxHealth - Damage;

    public bool IsDamaged => Damage > 0;

    /// <summary>Destroyed by an effect (Assassinate, Poisonous); removed at the next death check.</summary>
    public bool IsPendingDestroy { get; internal set; }

    /// <summary>
    /// Health dropped to 0 or below, or destroyed. The character stays in play until
    /// the next death check, exactly like "mortally wounded" in Hearthstone.
    /// </summary>
    public bool IsMortallyWounded => Health <= 0 || IsPendingDestroy;

    public bool IsFrozen { get; internal set; }

    /// <summary>Turn the character was frozen on; decides when it thaws.</summary>
    internal int FrozenOnTurn { get; set; }

    public int AttacksThisTurn { get; internal set; }

    public abstract string Name { get; }

    public abstract bool HasTaunt { get; }

    public abstract bool HasStealth { get; }

    public virtual int MaxAttacksPerTurn => 1;

    /// <summary>Can this character attack right now (ignoring targets)?</summary>
    public virtual bool CanAttack =>
        Attack > 0
        && AttacksThisTurn < MaxAttacksPerTurn
        && !IsFrozen
        && !IsMortallyWounded;

    protected Character(int id, Player controller) : base(id)
    {
        Controller = controller;
    }

    public override string ToString() => $"#{Id} {Name} {Attack}/{Health}";
}

public sealed class Hero : Character
{
    /// <summary>The hero card; changes when a hero card (Death Knight, Jaraxxus) is played.</summary>
    public CardDefinition Definition { get; internal set; }

    public override string Name => Definition.Name;

    public int Armor { get; internal set; }

    public override bool HasTaunt => false;

    /// <summary>Stealth until the owner's next turn (Valeera the Hollow).</summary>
    public bool IsStealthed { get; internal set; }

    public override bool HasStealth => IsStealthed;

    /// <summary>Hero attack = weapon attack + this-turn bonuses (Claw, Shapeshift).</summary>
    public override int Attack =>
        Math.Max(0, (Controller.Weapon?.Attack ?? 0) + BuffAttack + TemporaryAttack);

    internal int ExtraAttacksThisTurn { get; set; }

    public override int MaxAttacksPerTurn =>
        Controller.Weapon?.Definition.UnlimitedAttacks == true ? int.MaxValue
        : ExtraAttacksThisTurn + (Controller.Weapon?.HasKeyword(Keyword.Windfury) == true ? 2 : 1);

    internal Hero(int id, Player controller, CardDefinition definition) : base(id, controller)
    {
        Definition = definition;
        BaseMaxHealth = definition.Health;
    }
}

public sealed class Minion : Character
{
    /// <summary>A Magnetic attachment is a play-event subject, never a physical target in play.</summary>
    internal bool IsMagneticPlay { get; init; }
    public CardDefinition Definition { get; }

    public Keyword Keywords { get; internal set; }

    /// <summary>Keywords granted by auras, recalculated by the game.</summary>
    public Keyword AuraKeywords { get; internal set; }

    /// <summary>Silenced minions lose their card text: keywords, buffs, triggers, auras, deathrattles.</summary>
    public bool IsSilenced { get; internal set; }

    /// <summary>
    /// Attack and Health as it was summoned: as the card was in hand, or before board auras for
    /// a minion summoned another way. What play and summon triggers see from patch 11.2 (V15).
    /// </summary>
    internal (int Attack, int Health)? SummonStats { get; set; }

    /// <summary>
    /// Play and summon triggers see <see cref="SummonStats"/> in every patch: the minion is the form
    /// a Choose One transformation picked (V16).
    /// </summary>
    internal bool AlwaysSeenAsSummoned { get; set; }

    /// <summary>True on the turn the minion was summoned.</summary>
    internal bool SummonedThisTurn { get; set; }
    public bool IsSummoningSick { get; internal set; }

    /// <summary>Charge (the spell), Charged Devilsaur: only minions can be attacked this turn.</summary>
    public bool CantAttackHeroesThisTurn { get; internal set; }

    /// <summary>Shadow Madness: the minion goes back to this player at the end of the turn.</summary>
    public Player? ReturnAtTurnEndTo { get; internal set; }

    /// <summary>Corruption: the minion is destroyed at the start of this player's turn.</summary>
    public Player? DestroyAtTurnStartOf { get; internal set; }

    /// <summary>Cards this minion "remembers" (Carnivorous Cube: the minion it destroyed).</summary>
    public int? ChosenMinionId { get; internal set; }
    public int? ChosenCurseId { get; internal set; }
    internal HashSet<int> DollCurses { get; } = new();

    public List<CardDefinition> Remembered { get; } = new();

    /// <summary>Whose minions the remembered ones were (Moat Lurker resummons them for their owner).</summary>
    internal List<Player> RememberedOwners { get; } = new();

    public override string Name => Definition.Name;

    public override bool HasTaunt => HasKeyword(Keyword.Taunt);

    public override bool HasStealth => HasKeyword(Keyword.Stealth);

    public override int MaxAttacksPerTurn => HasKeyword(Keyword.Windfury) ? 2 : 1;

    public override bool CanAttack =>
        base.CanAttack
        && !IsDormant
        && !HasKeyword(Keyword.CantAttack)
        && (!IsSummoningSick || HasKeyword(Keyword.Charge) || HasKeyword(Keyword.Rush))
        && (IsSilenced || !Definition.AttacksOnlyAfterHero || Controller.Hero.AttacksThisTurn > 0)
        && (IsSilenced || !Definition.AttacksOnlyAfterSpell || Controller.SpellsCastThisTurn > 0);

    /// <summary>Lightspawn: attack always equals health.</summary>
    public override int Attack =>
        !IsSilenced && Definition.AttackEqualsHealth ? Math.Max(0, Health) : base.Attack;

    /// <summary>Spell Damage given by other cards (Tuskarr Fisherman, Ancient Mage).</summary>
    public int BonusSpellDamage { get; internal set; }

    public int SpellDamage => IsSilenced || IsDormant ? 0
        : Definition.SpellDamage + BonusSpellDamage + (IsDamaged ? Definition.SpellDamageWhileDamaged : 0);

    /// <summary>
    /// Dormant (The Darkness, Sherazin's seed) or permanent (Nether Portal): in a board slot,
    /// but can't attack, be attacked, targeted or affected; only "whileDormant" triggers work.
    /// </summary>
    public bool IsDormant { get; internal set; }

    /// <summary>
    /// Triggers given by other cards, working for whoever gave them (Blessing of Wisdom).
    /// Like Hearthstone's enchantments, each has its own place in the order of play.
    /// </summary>
    public List<(TriggerSpec Trigger, Player Owner, long Order)> ExtraTriggers { get; } = new();

    /// <summary>Magnetic attachments survive exact copies and are cleared by Silence.</summary>
    internal List<MagneticUpgrade> MagneticUpgrades { get; } = new();

    /// <summary>Spells its controller cast on this minion (Primalfin Champion).</summary>
    public List<CardDefinition> SpellsCastOnThis { get; } = new();

    /// <summary>Embrace Darkness: this player takes control at the start of their turn.</summary>
    public Player? StolenAtTurnStartBy { get; internal set; }

    public IReadOnlyList<TriggerSpec> Triggers =>
        (IsSilenced ? Enumerable.Empty<TriggerSpec>() : Definition.Triggers)
        .Concat(MagneticUpgrades.SelectMany(u => u.Definition.Triggers))
        .Where(t => t.WhileDormant == IsDormant).ToList();

    public IReadOnlyList<AuraSpec> Auras =>
        IsSilenced || IsDormant ? Array.Empty<AuraSpec>() : Definition.Auras;

    /// <summary>
    /// Deathrattles given by other effects (Living Spores, Ancestral Spirit), each with its own place
    /// in the order of play. Silence removes them.
    /// </summary>
    public List<(IReadOnlyList<Cards.Effects.EffectSpec> Effects, long Order)> ExtraDeathrattles { get; } = new();

    /// <summary>All of its Deathrattles: its own (unless silenced), then the given ones.</summary>
    public IReadOnlyList<Cards.Effects.EffectSpec> Deathrattle =>
        ExtraDeathrattles.Count == 0
            ? IsSilenced ? Array.Empty<Cards.Effects.EffectSpec>() : Definition.Deathrattle
            : (IsSilenced ? Enumerable.Empty<Cards.Effects.EffectSpec>() : Definition.Deathrattle)
                .Concat(ExtraDeathrattles.SelectMany(d => d.Effects)).ToList();

    /// <summary>Its Deathrattles with their places in the order of play: its own has the minion's.</summary>
    internal IEnumerable<(IReadOnlyList<Cards.Effects.EffectSpec> Effects, long Order)> DeathrattlesInOrder()
    {
        if (!IsSilenced && Definition.Deathrattle.Count > 0)
            yield return (Definition.Deathrattle, Order);
        foreach (var given in ExtraDeathrattles)
            yield return given;
    }

    internal void CopyEnchantmentsFrom(Minion original)
    {
        // An exact copy inherits the existing expiry, even if the printed Stealth already ended.
        if (Definition.TemporaryStealth)
            Enchantments.RemoveAll(e => e.SourceCardId == Definition.Id && e.Keywords == Keyword.Stealth && e.ExpiresAtStartOf != null);
        Enchantments.AddRange(original.Enchantments.Select(e => e.Copy()));
    }

    internal Minion(int id, Player controller, CardDefinition definition, long order)
        : base(id, controller)
    {
        Definition = definition;
        BaseAttack = definition.Attack;
        BaseMaxHealth = definition.Health;
        Keywords = definition.Keywords;
        if (definition.TemporaryStealth && Keywords.HasFlag(Keyword.Stealth))
            Enchantments.Add(new Enchantment
            {
                SourceCardId = definition.Id, Keywords = Keyword.Stealth, ExpiresAtStartOf = controller.Index
            });
        Order = order;
        IsSummoningSick = true;
    }

    public bool HasKeyword(Keyword keyword) => (AllKeywords & keyword) == keyword;

    /// <summary>Own keywords, auras' and ones granted for the game (Frost Lich Jaina).</summary>
    public Keyword AllKeywords
    {
        get
        {
            var keywords = Keywords | AuraKeywords;
            foreach (var (filter, granted) in Controller.GrantedKeywords)
            {
                if (filter.Race is null || Definition.Race == filter.Race || Definition.Race == Race.All)
                    keywords |= granted;
            }

            return keywords;
        }
    }
}

public sealed class Weapon : Entity
{
    public CardDefinition Definition { get; }

    /// <summary>Minions this weapon killed (Frostmourne).</summary>
    public List<CardDefinition> Remembered { get; } = new();

    public Player Owner { get; }

    /// <summary>Attack without auras; changed by buffs (Deadly Poison).</summary>
    public int BaseAttack { get; internal set; }

    /// <summary>Bonus from auras, recalculated by the game (Spiteful Smith, Spirit Claws, Bladed Gauntlet).</summary>
    public int AuraAttack { get; internal set; }

    /// <summary>Current attack. Setting it changes the base attack and keeps the aura bonus.</summary>
    public int Attack
    {
        get => Math.Max(0, BaseAttack + AuraAttack);
        internal set => BaseAttack = value - AuraAttack;
    }

    public int Durability { get; internal set; }

    /// <summary>Hit by a "destroy" effect this phase; it's destroyed in the Death Creation Step.</summary>
    public bool IsPendingDestroy { get; internal set; }

    /// <summary>
    /// Out of durability or pending destroy: still equipped until the Death Creation Step, where
    /// it's destroyed in the order of play with the minions that die (patch 9.0, rules.md V7).
    /// </summary>
    public bool IsBroken => IsPendingDestroy || Durability <= 0;

    public string Name => Definition.Name;

    internal Weapon(int id, Player owner, CardDefinition definition) : base(id)
    {
        Definition = definition;
        Owner = owner;
        BaseAttack = definition.Attack;
        Durability = definition.Durability;
    }

    /// <summary>What effects changed on this weapon, by card.</summary>
    public List<Enchantment> Enchantments { get; } = new();

    /// <summary>Keywords given to the weapon (Leeching Poison, Envenom Weapon).</summary>
    public Keyword ExtraKeywords { get; internal set; }
    internal Keyword TemporaryWeaponKeywords { get; set; }

    public Keyword Keywords => Definition.Keywords | ExtraKeywords | TemporaryWeaponKeywords;

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    public override string ToString() => $"#{Id} {Name} {Attack}/{Durability}";
}
