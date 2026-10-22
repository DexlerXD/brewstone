namespace BrewStone.Engine.Tests;

/// <summary>
/// A small hand-made sample in HearthstoneJSON's cards.json format, used instead of
/// downloading real data. Fields and markup follow the real files ([x], &lt;b&gt;, $N,
/// mechanics, playRequirements). One value is deliberately wrong to test how
/// differences are reported: Mana Wyrm has 2 health here (1/3 in late 2017).
/// </summary>
internal static class HsJsonSample
{
    public const string English = """
        [
          {"id":"CS2_029","dbfId":315,"name":"Fireball","text":"Deal $6 damage.","flavor":"This spell is useful for burning things.",
           "cardClass":"MAGE","set":"CORE","type":"SPELL","rarity":"FREE","cost":4,"collectible":true,
           "playRequirements":{"REQ_TARGET_TO_PLAY":0}},
          {"id":"NEW1_012","dbfId":405,"name":"Mana Wyrm","text":"Whenever you cast a spell, gain +1 Attack.",
           "cardClass":"MAGE","set":"EXPERT1","type":"MINION","rarity":"COMMON","cost":1,"attack":1,
           "health":2,"collectible":true},
          {"id":"CS2_172","dbfId":576,"name":"Bloodfen Raptor","cardClass":"NEUTRAL","set":"CORE","type":"MINION",
           "rarity":"FREE","race":"BEAST","cost":2,"attack":3,"health":2,"collectible":true},
          {"id":"CS2_179","dbfId":1311,"name":"Sen'jin Shieldmasta","text":"<b>Taunt</b>","cardClass":"NEUTRAL",
           "set":"CORE","type":"MINION","rarity":"FREE","cost":4,"attack":3,"health":5,"collectible":true,
           "mechanics":["TAUNT"]},
          {"id":"CS2_142","dbfId":672,"name":"Kobold Geomancer","text":"<b>Spell Damage +1</b>","cardClass":"NEUTRAL",
           "set":"CORE","type":"MINION","rarity":"FREE","cost":2,"attack":2,"health":2,"spellDamage":1,
           "collectible":true,"mechanics":["SPELLPOWER"]},
          {"id":"EX1_029","dbfId":658,"name":"Leper Gnome","text":"<b>Deathrattle:</b> Deal 2 damage to the enemy hero.",
           "cardClass":"NEUTRAL","set":"EXPERT1","type":"MINION","rarity":"COMMON","cost":1,"attack":1,"health":1,
           "collectible":true,"mechanics":["DEATHRATTLE"]},
          {"id":"CS2_033","dbfId":395,"name":"Water Elemental","text":"[x]<b>Freeze</b> any character\ndamaged by this minion.",
           "cardClass":"MAGE","set":"CORE","type":"MINION","rarity":"FREE","race":"ELEMENTAL","cost":4,"attack":3,
           "health":6,"collectible":true,"mechanics":["FREEZE"]},
          {"id":"CS2_112","dbfId":182,"name":"Arcanite Reaper","cardClass":"WARRIOR","set":"CORE","type":"WEAPON",
           "rarity":"FREE","cost":5,"attack":5,"durability":2,"collectible":true},
          {"id":"CFM_621","dbfId":40408,"name":"Kazakus","text":"<b>Battlecry:</b> If your deck has no duplicates, create a custom spell.",
           "cardClass":"NEUTRAL","classes":["MAGE","PRIEST","WARLOCK"],"multiClassGroup":"KABAL","set":"GANGS",
           "type":"MINION","rarity":"LEGENDARY","cost":4,"attack":3,"health":3,"collectible":true,"elite":true,
           "mechanics":["BATTLECRY"]},
          {"id":"EX1_284","dbfId":825,"name":"Azure Drake","text":"<b>Spell Damage +1</b>\n<b>Battlecry:</b> Draw a card.",
           "cardClass":"NEUTRAL","set":"HOF","type":"MINION","rarity":"RARE","race":"DRAGON","cost":5,"attack":4,
           "health":4,"spellDamage":1,"collectible":true,"mechanics":["BATTLECRY","SPELLPOWER"]},
          {"id":"HERO_08","dbfId":637,"name":"Jaina Proudmoore","cardClass":"MAGE","set":"CORE","type":"HERO",
           "rarity":"FREE","health":30,"collectible":true},
          {"id":"HERO_08a","dbfId":2829,"name":"Medivh","cardClass":"MAGE","set":"HERO_SKINS","type":"HERO",
           "rarity":"FREE","health":30,"collectible":true},
          {"id":"CS2_034","dbfId":807,"name":"Fireblast","text":"<b>Hero Power</b>\nDeal $1 damage.","cardClass":"MAGE",
           "set":"CORE","type":"HERO_POWER","cost":2,"playRequirements":{"REQ_TARGET_TO_PLAY":0}},
          {"id":"DREAM_02","dbfId":1810,"name":"Ysera Awakens","text":"Deal $5 damage to all characters except Ysera.",
           "cardClass":"DREAM","set":"EXPERT1","type":"SPELL","cost":2},
          {"id":"CS2_092e","dbfId":1077,"name":"Blessing of Kings","text":"+4/+4.","cardClass":"PALADIN","set":"CORE",
           "type":"ENCHANTMENT"},
          {"id":"TB_Placeholder","dbfId":99999,"name":"Placeholder","cardClass":"NEUTRAL","set":"TB","type":"MINION",
           "cost":0,"attack":0,"health":0}
        ]
        """;

    /// <summary>The same cards in Russian (only the ones the tests look at).</summary>
    public const string Russian = """
        [
          {"id":"CS2_029","dbfId":315,"name":"Огненный шар","text":"Наносит $6 ед. урона.","cardClass":"MAGE",
           "set":"CORE","type":"SPELL","rarity":"FREE","cost":4,"collectible":true},
          {"id":"CS2_179","dbfId":1311,"name":"Щитоносец Сен'джин","text":"<b>Провокация</b>","cardClass":"NEUTRAL",
           "set":"CORE","type":"MINION","rarity":"FREE","cost":4,"attack":3,"health":5,"collectible":true,
           "mechanics":["TAUNT"]},
          {"id":"EX1_029","dbfId":658,"name":"Прокаженный гном","text":"<b>Предсмертный хрип:</b> наносит 2 ед. урона вражескому герою.",
           "cardClass":"NEUTRAL","set":"EXPERT1","type":"MINION","rarity":"COMMON","cost":1,"attack":1,"health":1,
           "collectible":true,"mechanics":["DEATHRATTLE"]}
        ]
        """;
}
