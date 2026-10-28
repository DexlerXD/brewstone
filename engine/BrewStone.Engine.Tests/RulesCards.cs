using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Made-up cards for <see cref="RulesTests"/>: each one is the smallest card that shows one
/// Hearthstone rule (the real card it stands in for is named in the comment). Loaded on top of
/// <see cref="TestCards"/>, so heroes, the Coin and the Mote decks come from there.
/// </summary>
internal static class RulesCards
{
    public const string Json = """
        {
          "set": "TEST_RULES",
          "cards": [
            // ---------- Minions ----------
            // Knife Juggler: after you summon a minion, deal damage (to the hero, not random, for exact checks).
            { "id": "R_JUGGLER", "name": "Ring Juggler", "type": "minion", "cost": 2, "attack": 2, "health": 2,
              "triggers": [ { "on": "minionSummoned", "scope": "otherFriendlyMinion",
                              "effects": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] } ] },
            // Unstable Ghoul without Taunt.
            { "id": "R_GHOUL", "name": "Pop Ghoul", "type": "minion", "cost": 2, "attack": 1, "health": 1,
              "deathrattle": [ { "do": "damage", "amount": 1, "to": "allMinions" } ] },
            // Elven Archer.
            { "id": "R_ARCHER", "name": "Twig Archer", "type": "minion", "cost": 1, "attack": 1, "health": 1, "target": "anyMinion",
              "battlecry": [ { "do": "damage", "amount": 1, "to": "target" } ] },
            // Wild Pyromancer.
            { "id": "R_PYRO", "name": "Ember Juggler", "type": "minion", "cost": 2, "attack": 2, "health": 2,
              "triggers": [ { "on": "afterSpellCast", "effects": [ { "do": "damage", "amount": 1, "to": "allMinions" } ] } ] },
            // Violet Teacher / Mana Wyrm: a "whenever you cast a spell" trigger, here hurting enemy minions.
            { "id": "R_TEACHER", "name": "Spark Tutor", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "spellCast", "effects": [ { "do": "damage", "amount": 1, "to": "enemyMinions" } ] } ] },
            // Harvest Golem shrunk to 1/1.
            { "id": "R_SEEDLING", "name": "Seedling", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "deathrattle": [ { "do": "summon", "card": "R_SPROUT" } ] },
            { "id": "R_SPROUT", "name": "Sprout", "type": "minion", "cost": 1, "attack": 1, "health": 1, "collectible": false },
            { "id": "R_TURTLE", "name": "Shell Turtle", "type": "minion", "cost": 2, "attack": 2, "health": 3 },
            { "id": "R_FOOTMAN", "name": "Plain Footman", "type": "minion", "cost": 1, "attack": 2, "health": 1 },
            { "id": "R_SHEEP", "name": "Woolly", "type": "minion", "cost": 1, "attack": 1, "health": 1, "collectible": false },
            // Cult Master, with armor instead of a card so the log order is easy to read.
            { "id": "R_MOURNER", "name": "Grave Mourner", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "minionDied", "scope": "otherFriendlyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "R_BOOMER", "name": "Last Gasp", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "deathrattle": [ { "do": "gainArmor", "amount": 2 } ] },
            // Acolyte of Pain, with armor instead of a card.
            { "id": "R_SUFFERER", "name": "Pained Monk", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // A Deathrattle that hurts its own hero (for a game that ends in a draw).
            { "id": "R_MARTYR", "name": "Doomed Zealot", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "deathrattle": [ { "do": "damage", "amount": 5, "to": "friendlyHero" } ] },
            // Baron Geddon and Healing Totem.
            { "id": "R_SCORCHER", "name": "Scorcher", "type": "minion", "cost": 7, "attack": 7, "health": 5,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "damage", "amount": 2, "to": "allOtherCharacters" } ] } ] },
            { "id": "R_MENDER", "name": "Mending Idol", "type": "minion", "cost": 1, "attack": 0, "health": 2,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "heal", "amount": 1, "to": "friendlyMinions" } ] } ] },
            { "id": "R_EOT_IMP", "name": "Dusk Imp", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "R_DAWN", "name": "Dawn Herald", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "triggers": [ { "on": "turnStart", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // An ordinary trigger condition, checked when the trigger resolves (R10b).
            { "id": "R_ARMORER", "name": "Plate Smith", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "gainArmor", "amount": 5 } ] } ] },
            { "id": "R_BULWARK", "name": "Bulwark Keeper", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "turnEnd", "if": { "armor": { "min": 5 } }, "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // Nat Pagle-like, giving a spell, and an Alarm-o-Bot-like queuing condition (E13).
            { "id": "R_FISHER", "name": "Dawn Angler", "type": "minion", "cost": 2, "attack": 0, "health": 4,
              "triggers": [ { "on": "turnStart", "effects": [ { "do": "addOneOf", "cards": ["R_SMITE"] } ] } ] },
            { "id": "R_HOPEFUL", "name": "Hopeful Scholar", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "turnStart", "queueIf": { "holding": { "type": "spell" } }, "exception": "E13",
                              "effects": [ { "do": "gainArmor", "amount": 3 } ] } ] },
            // A minion that reacts to the same event as Snipe-like Secrets.
            { "id": "R_SPOTTER", "name": "Lookout", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // A chain: damage to this minion hurts its hero, and the Warden reacts to that.
            { "id": "R_ECHO", "name": "Echoing Husk", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [ { "do": "damage", "amount": 1, "to": "friendlyHero" } ] } ] },
            { "id": "R_WARDEN", "name": "Hearth Warden", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "damageTaken", "scope": "friendlyHero", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // Shadowboxer-like: hits the defender while the attack is being prepared.
            { "id": "R_STRIKER", "name": "Opening Striker", "type": "minion", "cost": 2, "attack": 2, "health": 3,
              "triggers": [ { "on": "attack", "scope": "self", "effects": [ { "do": "damage", "amount": 2, "to": "defender" } ] } ] },
            // Anub'ar Ambusher: its Deathrattle bounces a friendly minion.
            { "id": "R_SNATCHER", "name": "Tunnel Snatcher", "type": "minion", "cost": 2, "attack": 1, "health": 1,
              "deathrattle": [ { "do": "returnToHand", "to": "friendlyMinions" } ] },
            // Chromaggus/Shadowfiend-like "whenever you draw a card", and a "Casts When Drawn" spell.
            { "id": "R_SCRIBE", "name": "Draw Scribe", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "triggers": [ { "on": "cardDrawn", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "R_TRIPWIRE", "name": "Tripwire", "type": "spell", "cost": 0, "castWhenDrawn": true, "collectible": false,
              "effects": [ { "do": "gainArmor", "amount": 2 }, { "do": "draw" } ] },
            // Flesheating Ghoul-like, for both players.
            { "id": "R_GRAVEWATCH", "name": "Gravewatcher", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "minionDied", "scope": "anyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            // Dragon Egg and its Whelp; a two-step spell like Blizzard; missiles like Mad Bomber.
            { "id": "R_EGG", "name": "Shell Egg", "type": "minion", "cost": 1, "attack": 0, "health": 2,
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [ { "do": "summon", "card": "R_WHELP" } ] } ] },
            { "id": "R_WHELP", "name": "Hatchling", "type": "minion", "cost": 1, "attack": 2, "health": 1, "collectible": false },
            { "id": "R_FROSTFALL", "name": "Frostfall", "type": "spell", "cost": 2,
              "effects": [ { "do": "damage", "amount": 1, "to": "enemyMinions" }, { "do": "freeze", "to": "enemyMinions" } ] },
            { "id": "R_MISSILES", "name": "Two Sparks", "type": "spell", "cost": 1,
              "effects": [ { "do": "splitDamage", "amount": 2, "among": "enemyMinions" } ] },
            // Starving Buzzard / Murloc Tidecaller: "whenever you summon", in the Summon Resolution Step.
            { "id": "R_TIDE", "name": "Tide Watcher", "type": "minion", "cost": 1, "attack": 1, "health": 2,
              "triggers": [ { "on": "summoned", "scope": "otherFriendlyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "R_HERALD", "name": "Loud Herald", "type": "minion", "cost": 2, "attack": 2, "health": 2,
              "battlecry": [ { "do": "damage", "amount": 2, "to": "enemyHero" } ] },
            { "id": "R_TWO_RECRUITS", "name": "Call Two", "type": "spell", "cost": 2,
              "effects": [ { "do": "summon", "card": "R_SPROUT", "count": 2 } ] },
            // Weapons with a Deathrattle and a Battlecry; a Hero card.
            { "id": "R_OLD_AXE", "name": "Old Axe", "type": "weapon", "cost": 1, "attack": 1, "durability": 2,
              "deathrattle": [ { "do": "gainArmor", "amount": 3 } ] },
            { "id": "R_NEW_AXE", "name": "New Axe", "type": "weapon", "cost": 2, "attack": 2, "durability": 2,
              "battlecry": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] },
            { "id": "R_HERO_CARD", "name": "Lich Mage", "type": "hero", "class": "mage", "cost": 5, "health": 30, "armor": 5,
              "heroPower": "T_HP_MEND", "battlecry": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] },
            // Noble Sacrifice; a Snake Trap-like Secret for attacks on your minions; a minion that reacts
            // to the Attack event on its hero (only for the final defender).
            { "id": "R_DECOY", "name": "Decoy", "type": "spell", "cost": 1, "keywords": ["secret"],
              "triggers": [ { "on": "proposedAttack", "scope": "enemy", "effects": [
                { "do": "summon", "card": "R_SPROUT" }, { "do": "redirectAttack", "to": "lastSummoned" } ] } ] },
            { "id": "R_GUARD_TRAP", "name": "Guard Trap", "type": "spell", "cost": 2, "keywords": ["secret"],
              "triggers": [ { "on": "proposedAttacked", "scope": "friendlyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "R_WATCHMAN", "name": "Watchman", "type": "minion", "cost": 2, "attack": 0, "health": 4,
              "triggers": [ { "on": "attacked", "scope": "friendlyHero", "effects": [ { "do": "gainArmor", "amount": 5 } ] } ] },
            // Auchenai Soulpriest and a Lifesteal minion.
            { "id": "R_SOULPRIEST", "name": "Grim Confessor", "type": "minion", "cost": 4, "attack": 3, "health": 5,
              "playerAuras": ["healingDamages"] },
            { "id": "R_LEECH", "name": "Blood Leech", "type": "minion", "cost": 2, "attack": 2, "health": 3, "keywords": ["lifesteal"] },

            // Stormwind Champion shrunk to 3/3.
            { "id": "R_CHAMPION", "name": "Banner Captain", "type": "minion", "cost": 3, "attack": 3, "health": 3,
              "auras": [ { "attack": 1, "health": 1, "to": "otherFriendlyMinions" } ] },
            // Amani Berserker that gains armor equal to its attack whenever it's damaged.
            { "id": "R_BERSERK", "name": "Rage Troll", "type": "minion", "cost": 2, "attack": 2, "health": 3,
              "auras": [ { "attack": 3, "to": "self", "while": "damaged" } ],
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [ { "do": "gainArmor", "amountFrom": "selfAttack" } ] } ] },
            // "Whenever you play a card" (On Play), healing your hero.
            { "id": "R_MEDIC", "name": "Field Medic", "type": "minion", "cost": 2, "attack": 1, "health": 3,
              "triggers": [ { "on": "cardPlayed", "effects": [ { "do": "heal", "amount": 2, "to": "friendlyHero" } ] } ] },

            // Ice Breaker-like, with armor: the weapon's own trigger on its last charge.
            { "id": "R_LAST_EDGE", "name": "Last Edge", "type": "weapon", "cost": 1, "attack": 1, "durability": 1,
              "triggers": [ { "on": "damageTaken", "scope": "anyMinion", "byThis": true, "effects": [ { "do": "gainArmor", "amount": 3 } ] } ] },
            // Death's Bite-like, with armor.
            { "id": "R_GRIM_BLADE", "name": "Grim Blade", "type": "weapon", "cost": 1, "attack": 1, "durability": 2,
              "deathrattle": [ { "do": "gainArmor", "amount": 1 } ] },
            // Blood of The Ancient One.
            { "id": "R_BLOOD", "name": "Old Blood", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "script", "name": "ancientOne", "cards": ["R_ANCIENT"] } ] } ] },
            { "id": "R_ANCIENT", "name": "Ancient", "type": "minion", "cost": 9, "attack": 9, "health": 9, "collectible": false },
            // Ravenous Pterrordax with armor instead of Adapt.
            { "id": "R_PTERRO", "name": "Hungry Flyer", "type": "minion", "cost": 4, "attack": 4, "health": 4, "target": "friendlyMinion",
              "battlecry": [ { "do": "destroy", "to": "target" }, { "do": "forcedDeathPhase" }, { "do": "gainArmor", "amount": 5 } ] },

            // ---------- Spells ----------
            { "id": "R_SMITE", "name": "Smite", "type": "spell", "cost": 1, "target": "anyMinion",
              "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] },
            // Damage, then healing, in one spell (Holy Fire's halves swapped).
            { "id": "R_DRAIN", "name": "Life Tap Bolt", "type": "spell", "cost": 1, "target": "anyMinion",
              "effects": [ { "do": "damage", "amount": 5, "to": "target" }, { "do": "heal", "amount": 2, "to": "friendlyHero" } ] },
            // Blade Flurry with a fixed amount.
            { "id": "R_SHATTER", "name": "Shatter Blade", "type": "spell", "cost": 1,
              "effects": [ { "do": "destroyWeapon", "player": "friendly" }, { "do": "damage", "amount": 2, "to": "allMinions" } ] },
            { "id": "R_RIPPLE", "name": "Ripple", "type": "spell", "cost": 1,
              "effects": [ { "do": "damage", "amount": 1, "to": "enemyMinions" } ] },
            { "id": "R_BACKFIRE", "name": "Backfire", "type": "spell", "cost": 1,
              "effects": [ { "do": "damage", "amount": 1, "to": "friendlyHero" }, { "do": "damage", "amount": 1, "to": "enemyMinions" } ] },
            { "id": "R_CALL_PYRO", "name": "Call the Juggler", "type": "spell", "cost": 1,
              "effects": [ { "do": "summon", "card": "R_PYRO" } ] },
            { "id": "R_SURGE", "name": "Static Surge", "type": "spell", "cost": 1, "overload": 2,
              "effects": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] },

            // ---------- Weapons ----------
            // Truesilver Champion.
            { "id": "R_BLADE", "name": "Mending Blade", "type": "weapon", "cost": 4, "attack": 2, "durability": 2,
              "triggers": [ { "on": "attack", "scope": "friendlyHero", "effects": [ { "do": "heal", "amount": 2, "to": "friendlyHero" } ] } ] },
            { "id": "R_EOT_BLADE", "name": "Dusk Blade", "type": "weapon", "cost": 1, "attack": 1, "durability": 2,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },

            // ---------- Secrets ----------
            // Explosive Trap.
            { "id": "R_TRAP", "name": "Blast Trap", "type": "spell", "cost": 2, "keywords": ["secret"],
              "triggers": [ { "on": "proposedAttacked", "scope": "friendlyHero", "effects": [ { "do": "damage", "amount": 2, "to": "enemyCharacters" } ] } ] },
            // Counterspell.
            { "id": "R_COUNTER", "name": "Nullify", "type": "spell", "cost": 3, "keywords": ["secret"],
              "triggers": [ { "on": "spellCast", "scope": "enemy", "effects": [ { "do": "counter" } ] } ] },
            // Spellbender.
            { "id": "R_BENDER", "name": "Mirror Ward", "type": "spell", "cost": 3, "keywords": ["secret"],
              "triggers": [ { "on": "spellText", "scope": "enemy", "if": { "castOn": { "type": "minion" } },
                              "effects": [ { "do": "summon", "card": "R_BENDER_TOKEN" }, { "do": "redirectSpell" } ] } ] },
            { "id": "R_BENDER_TOKEN", "name": "Ward Image", "type": "minion", "cost": 1, "attack": 1, "health": 3, "collectible": false },
            // Explosive Runes (without the excess damage) and Potion of Polymorph.
            { "id": "R_RUNES", "name": "Blast Runes", "type": "spell", "cost": 3, "keywords": ["secret"],
              "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "damage", "amount": 6, "to": "eventSubject" } ] } ] },
            // Redemption: resolves after the player's other death triggers (E1); "the board is not full"
            // is checked when it would queue and again when it resolves (E13).
            { "id": "R_REVIVE", "name": "Second Wind", "type": "spell", "cost": 1, "keywords": ["secret"],
              "triggers": [ { "on": "minionDied", "scope": "friendlyMinion", "priority": "last",
                              "queueIf": { "not": { "control": { "min": 7 } } }, "exception": "E1, E13",
                              "effects": [ { "do": "resummon", "to": "eventSubject", "health": 1 } ] } ] },
            // Getaway Kodo: "your hand is not full" when queued and when resolving (E13).
            { "id": "R_KODO", "name": "Escape Mule", "type": "spell", "cost": 1, "keywords": ["secret"],
              "triggers": [ { "on": "minionDied", "scope": "friendlyMinion",
                              "queueIf": { "handSize": { "max": 9 } }, "exception": "E13",
                              "effects": [ { "do": "copyToHand", "to": "eventSubject" } ] } ] },
            { "id": "R_POTION", "name": "Woolly Draught", "type": "spell", "cost": 3, "keywords": ["secret"],
              "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "transform", "card": "R_SHEEP", "to": "eventSubject" } ] } ] },
            // Snipe-like, but harmless: for checking the order against minion triggers.
            { "id": "R_WATCH", "name": "Watchful Eye", "type": "spell", "cost": 2, "keywords": ["secret"],
              "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] }
          ]
        }
        """;

    public static readonly CardDatabase Database = TestCards.Database.With(("rules.json", Json));

    private static CardDefinition Get(string id) => Database.Get(id);

    public static CardDefinition Juggler => Get("R_JUGGLER");
    public static CardDefinition Ghoul => Get("R_GHOUL");
    public static CardDefinition Archer => Get("R_ARCHER");
    public static CardDefinition Pyro => Get("R_PYRO");
    public static CardDefinition Teacher => Get("R_TEACHER");
    public static CardDefinition Seedling => Get("R_SEEDLING");
    public static CardDefinition Sprout => Get("R_SPROUT");
    public static CardDefinition Turtle => Get("R_TURTLE");
    public static CardDefinition Footman => Get("R_FOOTMAN");
    public static CardDefinition Sheep => Get("R_SHEEP");
    public static CardDefinition Mourner => Get("R_MOURNER");
    public static CardDefinition Boomer => Get("R_BOOMER");
    public static CardDefinition Sufferer => Get("R_SUFFERER");
    public static CardDefinition Martyr => Get("R_MARTYR");
    public static CardDefinition Scorcher => Get("R_SCORCHER");
    public static CardDefinition Mender => Get("R_MENDER");
    public static CardDefinition EotImp => Get("R_EOT_IMP");
    public static CardDefinition Dawn => Get("R_DAWN");
    public static CardDefinition Spotter => Get("R_SPOTTER");
    public static CardDefinition Echo => Get("R_ECHO");
    public static CardDefinition Warden => Get("R_WARDEN");
    public static CardDefinition Striker => Get("R_STRIKER");
    public static CardDefinition Snatcher => Get("R_SNATCHER");
    public static CardDefinition Scribe => Get("R_SCRIBE");
    public static CardDefinition Tripwire => Get("R_TRIPWIRE");
    public static CardDefinition Gravewatch => Get("R_GRAVEWATCH");
    public static CardDefinition Egg => Get("R_EGG");
    public static CardDefinition Whelp => Get("R_WHELP");
    public static CardDefinition Frostfall => Get("R_FROSTFALL");
    public static CardDefinition Missiles => Get("R_MISSILES");
    public static CardDefinition Tide => Get("R_TIDE");
    public static CardDefinition Herald => Get("R_HERALD");
    public static CardDefinition TwoRecruits => Get("R_TWO_RECRUITS");
    public static CardDefinition OldAxe => Get("R_OLD_AXE");
    public static CardDefinition NewAxe => Get("R_NEW_AXE");
    public static CardDefinition HeroCard => Get("R_HERO_CARD");
    public static CardDefinition Decoy => Get("R_DECOY");
    public static CardDefinition GuardTrap => Get("R_GUARD_TRAP");
    public static CardDefinition Watchman => Get("R_WATCHMAN");
    public static CardDefinition Soulpriest => Get("R_SOULPRIEST");
    public static CardDefinition Leech => Get("R_LEECH");
    public static CardDefinition Smite => Get("R_SMITE");
    public static CardDefinition Ripple => Get("R_RIPPLE");
    public static CardDefinition Backfire => Get("R_BACKFIRE");
    public static CardDefinition CallPyro => Get("R_CALL_PYRO");
    public static CardDefinition Surge => Get("R_SURGE");
    public static CardDefinition Blade => Get("R_BLADE");
    public static CardDefinition EotBlade => Get("R_EOT_BLADE");
    public static CardDefinition Trap => Get("R_TRAP");
    public static CardDefinition Counter => Get("R_COUNTER");
    public static CardDefinition Bender => Get("R_BENDER");
    public static CardDefinition BenderToken => Get("R_BENDER_TOKEN");
    public static CardDefinition Runes => Get("R_RUNES");
    public static CardDefinition Potion => Get("R_POTION");
    public static CardDefinition Watch => Get("R_WATCH");
    public static CardDefinition Revive => Get("R_REVIVE");
    public static CardDefinition Kodo => Get("R_KODO");
    public static CardDefinition Armorer => Get("R_ARMORER");
    public static CardDefinition Bulwark => Get("R_BULWARK");
    public static CardDefinition Fisher => Get("R_FISHER");
    public static CardDefinition Hopeful => Get("R_HOPEFUL");
    public static CardDefinition Champion => Get("R_CHAMPION");
    public static CardDefinition Berserk => Get("R_BERSERK");
    public static CardDefinition Medic => Get("R_MEDIC");
    public static CardDefinition Drain => Get("R_DRAIN");
    public static CardDefinition LastEdge => Get("R_LAST_EDGE");
    public static CardDefinition GrimBlade => Get("R_GRIM_BLADE");
    public static CardDefinition Blood => Get("R_BLOOD");
    public static CardDefinition Ancient => Get("R_ANCIENT");
    public static CardDefinition Pterro => Get("R_PTERRO");
    public static CardDefinition Shatter => Get("R_SHATTER");
}
