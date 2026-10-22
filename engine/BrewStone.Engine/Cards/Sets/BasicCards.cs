namespace BrewStone.Engine.Cards.Sets;

/// <summary>
/// First batch of Basic cards: enough for a Mage vs Warlock game.
/// Ids follow HearthstoneJSON so card data can be imported later.
/// </summary>
public static class BasicCards
{
    #region Hero powers

    public static readonly CardDefinition Fireblast = new()
    {
        Id = "CS2_034",
        Name = "Fireblast",
        Cost = 2,
        Type = CardType.HeroPower,
        Class = CardClass.Mage,
        Text = "Deal 1 damage.",
        Collectible = false,
        Target = TargetType.AnyCharacter,
        OnPlay = ctx => ctx.Game.DealDamage(ctx.Source, ctx.RequiredTarget, 1),
    };

    public static readonly CardDefinition LifeTap = new()
    {
        Id = "CS2_056",
        Name = "Life Tap",
        Cost = 2,
        Type = CardType.HeroPower,
        Class = CardClass.Warlock,
        Text = "Draw a card and take 2 damage.",
        Collectible = false,
        OnPlay = ctx =>
        {
            ctx.Game.DrawCard(ctx.Controller);
            ctx.Game.DealDamage(ctx.Source, ctx.Controller.Hero, 2);
        },
    };

    #endregion

    #region Tokens

    public static readonly CardDefinition TheCoin = new()
    {
        Id = "GAME_005",
        Name = "The Coin",
        Cost = 0,
        Type = CardType.Spell,
        Text = "Gain 1 Mana Crystal this turn only.",
        Collectible = false,
        OnPlay = ctx => ctx.Game.GainMana(ctx.Controller, 1),
    };

    #endregion

    #region Mage

    public static readonly CardDefinition ArcaneMissiles = new()
    {
        Id = "EX1_277",
        Name = "Arcane Missiles",
        Cost = 1,
        Type = CardType.Spell,
        Class = CardClass.Mage,
        Text = "Deal 3 damage randomly split among all enemies.",
        OnPlay = ctx =>
        {
            for (var i = 0; i < 3; i++)
            {
                // Each missile picks among enemies that are still alive.
                var targets = ctx.Game.GetValidTargets(TargetType.EnemyCharacter, ctx.Controller);
                if (targets.Count == 0)
                    return;

                ctx.Game.DealDamage(ctx.Source, ctx.Game.Rng.Pick(targets), 1);
            }
        },
    };

    public static readonly CardDefinition ArcaneExplosion = new()
    {
        Id = "CS2_025",
        Name = "Arcane Explosion",
        Cost = 2,
        Type = CardType.Spell,
        Class = CardClass.Mage,
        Text = "Deal 1 damage to all enemy minions.",
        OnPlay = ctx =>
        {
            foreach (var minion in ctx.Controller.Opponent.Board.ToList())
                ctx.Game.DealDamage(ctx.Source, minion, 1);
        },
    };

    public static readonly CardDefinition ArcaneIntellect = new()
    {
        Id = "CS2_023",
        Name = "Arcane Intellect",
        Cost = 3,
        Type = CardType.Spell,
        Class = CardClass.Mage,
        Text = "Draw 2 cards.",
        OnPlay = ctx =>
        {
            ctx.Game.DrawCard(ctx.Controller);
            ctx.Game.DrawCard(ctx.Controller);
        },
    };

    public static readonly CardDefinition Fireball = new()
    {
        Id = "CS2_029",
        Name = "Fireball",
        Cost = 4,
        Type = CardType.Spell,
        Class = CardClass.Mage,
        Text = "Deal 6 damage.",
        Target = TargetType.AnyCharacter,
        OnPlay = ctx => ctx.Game.DealDamage(ctx.Source, ctx.RequiredTarget, 6),
    };

    #endregion

    #region Warlock

    public static readonly CardDefinition MortalCoil = new()
    {
        Id = "EX1_302",
        Name = "Mortal Coil",
        Cost = 1,
        Type = CardType.Spell,
        Class = CardClass.Warlock,
        Text = "Deal 1 damage to a minion. If that kills it, draw a card.",
        Target = TargetType.AnyMinion,
        OnPlay = ctx =>
        {
            var target = ctx.RequiredTarget;
            ctx.Game.DealDamage(ctx.Source, target, 1);
            if (target.IsMortallyWounded)
                ctx.Game.DrawCard(ctx.Controller);
        },
    };

    public static readonly CardDefinition Voidwalker = new()
    {
        Id = "CS2_065",
        Name = "Voidwalker",
        Cost = 1,
        Type = CardType.Minion,
        Class = CardClass.Warlock,
        Attack = 1,
        Health = 3,
        Keywords = Keyword.Taunt,
        Text = "Taunt",
    };

    public static readonly CardDefinition Succubus = new()
    {
        Id = "EX1_306",
        Name = "Succubus",
        Cost = 2,
        Type = CardType.Minion,
        Class = CardClass.Warlock,
        Attack = 4,
        Health = 3,
        Text = "Battlecry: Discard a random card.",
        OnPlay = ctx => ctx.Game.DiscardRandomCard(ctx.Controller),
    };

    public static readonly CardDefinition Hellfire = new()
    {
        Id = "CS2_062",
        Name = "Hellfire",
        Cost = 4,
        Type = CardType.Spell,
        Class = CardClass.Warlock,
        Text = "Deal 3 damage to ALL characters.",
        OnPlay = ctx =>
        {
            foreach (var character in ctx.Game.AllCharacters.ToList())
                ctx.Game.DealDamage(ctx.Source, character, 3);
        },
    };

    #endregion

    #region Neutral

    public static readonly CardDefinition Wisp = Vanilla("CS2_231", "Wisp", 0, 1, 1);

    public static readonly CardDefinition MurlocRaider = Vanilla("CS2_168", "Murloc Raider", 1, 2, 1);

    public static readonly CardDefinition StonetuskBoar =
        Vanilla("CS2_171", "Stonetusk Boar", 1, 1, 1, Keyword.Charge);

    public static readonly CardDefinition ElvenArcher = new()
    {
        Id = "CS2_189",
        Name = "Elven Archer",
        Cost = 1,
        Type = CardType.Minion,
        Attack = 1,
        Health = 1,
        Text = "Battlecry: Deal 1 damage.",
        Target = TargetType.AnyCharacter,
        OnPlay = ctx => ctx.Game.DealDamage(ctx.Source, ctx.RequiredTarget, 1),
    };

    public static readonly CardDefinition BloodfenRaptor = Vanilla("CS2_172", "Bloodfen Raptor", 2, 3, 2);

    public static readonly CardDefinition RiverCrocolisk = Vanilla("CS2_120", "River Crocolisk", 2, 2, 3);

    public static readonly CardDefinition FrostwolfGrunt =
        Vanilla("CS2_121", "Frostwolf Grunt", 2, 2, 2, Keyword.Taunt);

    public static readonly CardDefinition IronfurGrizzly =
        Vanilla("CS2_125", "Ironfur Grizzly", 3, 3, 3, Keyword.Taunt);

    public static readonly CardDefinition BluegillWarrior =
        Vanilla("CS2_173", "Bluegill Warrior", 2, 2, 1, Keyword.Charge);

    public static readonly CardDefinition ChillwindYeti = Vanilla("CS2_182", "Chillwind Yeti", 4, 4, 5);

    public static readonly CardDefinition BoulderfistOgre = Vanilla("CS2_200", "Boulderfist Ogre", 6, 6, 7);

    #endregion

    /// <summary>Every card defined in this set.</summary>
    public static IReadOnlyList<CardDefinition> All { get; } = new[]
    {
        Fireblast, LifeTap, TheCoin,
        ArcaneMissiles, ArcaneExplosion, ArcaneIntellect, Fireball,
        MortalCoil, Voidwalker, Succubus, Hellfire,
        Wisp, MurlocRaider, StonetuskBoar, ElvenArcher, BloodfenRaptor, RiverCrocolisk,
        FrostwolfGrunt, IronfurGrizzly, BluegillWarrior, ChillwindYeti, BoulderfistOgre,
    };

    private static CardDefinition Vanilla(
        string id, string name, int cost, int attack, int health, Keyword keywords = Keyword.None)
    {
        return new CardDefinition
        {
            Id = id,
            Name = name,
            Cost = cost,
            Type = CardType.Minion,
            Attack = attack,
            Health = health,
            Keywords = keywords,
            Text = keywords == Keyword.None ? "" : keywords.ToString(),
        };
    }
}
