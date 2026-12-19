# Формат карт

У карты два слоя:

- **поведение** — что карта делает (эффекты, триггеры, ауры). Пишем мы, в JSON;
- **данные** — что на ней напечатано (название, стоимость, статы, текст, ключевые слова).
  Можно взять из наших же файлов или импортировать из HearthstoneJSON для
  конкретного билда игры (см. «Импорт из HearthstoneJSON» ниже).

Карты описываются в JSON. Встроенное поведение карт Hearthstone лежит в
`engine/BrewStone.Engine/Data/Cards/hearthstone/` и вшивается в движок; данных
(названий, статов, текстов) в репозитории нет — они приходят из импорта. Свои карты можно
положить в любую папку и загрузить:

```csharp
var cards = CardDatabase.Default.WithDirectory("my-cards");
var game = new Game(new GameSetup { ..., Cards = cards });
```

В консольном клиенте: `dotnet run --project engine/BrewStone.Cli -- --cards my-cards`.

Загрузчик проверяет всё сразу и пишет понятные ошибки, например
`my.json: T1 (Ember Imp): battlecry[0]: unknown field 'ammount'`.
В файлах можно писать комментарии `//` и оставлять висячие запятые.

## Файл

```json
{
  "set": "MYSET",
  "cards": [ { ... }, { ... } ]
}
```

Карты могут ссылаться друг на друга между файлами (например, `summon` токена
из другого файла). Id должны быть уникальными; для настоящих карт Hearthstone
используем id из HearthstoneJSON (`CS2_029`).

### Группы карт (`groups`)

Механики сетов, которым нужен список карт, берут его из данных, а не из кода движка.
Группа — именованный список id на уровне файла:

```json
{
  "behaviourOnly": true,
  "groups": { "jadeGolems": ["CFM_712_t01", "CFM_712_t02", "…"] },
  "cards": []
}
```

Движок знает группы `cthun` (К'Тун, на которого действует `buffCthun`), `jadeGolems`
(токены нефритовых големов, от 1/1) и `adaptations` (варианты Адаптации). Карта с
`buffCthun`, `summonJade` или `adapt` не загрузится без своей группы. Группы Hearthstone —
в `Data/Cards/hearthstone/groups.json`. Имя группы должно быть уникальным среди всех
файлов; в файле данных (импорт) групп быть не может.

### Файлы только с поведением

Для карт настоящего Hearthstone статы и тексты берутся из импорта, поэтому
их поведение пишется без статов, с `"behaviourOnly": true` на уровне файла:

```json
{
  "behaviourOnly": true,
  "cards": [
    { "id": "EX1_029", "name": "Leper Gnome", "type": "minion",
      "deathrattle": [ { "do": "damage", "amount": 2, "to": "enemyHero" } ] }
  ]
}
```

`name` здесь только для читаемости. Поля данных (`cost`, `attack`, `health`, `text`...)
запрещены. Пока данные не подключены, такие карты ждут их и в игре недоступны.
Если в данных карты нет (опечатка в id или карта из другого билда), отчёт `report`
об этом скажет.

`"ignoreDataKeywords": true` — не брать ключевые слова из данных. Нужно для карт
с условными ключевыми словами: у Southsea Deckhand Рывок есть только при оружии.

Поведение карт Hearthstone лежит в `engine/BrewStone.Engine/Data/Cards/hearthstone/`:
`heroes.json` (герои, силы героя, Монетка), `basic.json`, `classic.json`,
`standard2017-neutral.json` и по файлу на каждый из девяти классов
(`standard2017-mage.json`, `standard2017-warlock.json` и т.д.). В начале каждого файла перечислены карты, которые пока не сделаны. Карты без собственного поведения («ванильные»: только статы
и ключевые слова) туда не записываются — они работают прямо из импорта.

Тесты движка не зависят от импорта: у них свой набор придуманных карт
(`engine/BrewStone.Engine.Tests/TestCards.cs`).

## Поля карты

| Поле | Для каких карт | Описание |
|---|---|---|
| `id`, `name`, `type` | все | обязательные. `type`: `minion`, `spell`, `weapon`, `heroPower`, `hero` |
| `cost` | все | стоимость |
| `dbfId` | все | числовой id Hearthstone, нужен для кодов колод |
| `set` | все | набор карты, если отличается от набора файла |
| `class` | все | `neutral` (по умолчанию), `mage`, `warlock`, ... |
| `classes` | все | для мультиклассовых карт (Kabal и т.п.): `["mage", "priest", "warlock"]` |
| `rarity` | все | `free`, `common`, `rare`, `epic`, `legendary` |
| `race` | существа | `beast`, `demon`, `dragon`, `elemental`, `mechanical`, `murloc`, `pirate`, `totem`, `all` |
| `attack`, `health` | существа | |
| `health` | герои | здоровье героя |
| `armor` | герои | броня, которую даёт карта героя при розыгрыше (рыцари смерти) |
| `attack`, `durability` | оружие | |
| `keywords` | существа, оружие, заклинания | список: `taunt`, `charge`, `rush`, `echo`, `divineShield`, `windfury`, `stealth`, `poisonous`, `lifesteal`, `freeze`, `cantAttack`, `elusive` (нельзя выбрать целью заклинаний и сил героя), `secret` (заклинание — секрет) |
| `overload` | все | Перегрузка: столько кристаллов будет заблокировано на следующий ход |
| `spellDamage` | существа | +N к урону заклинаний |
| `spellDamageWhileDamaged` | существа | дополнительный урон заклинаний, пока существо ранено. Немота и спячка отключают бонус |
| `text` | все | текст для показа игроку, на правила не влияет |
| `collectible` | все | `false` для токенов, сил героя, героев |
| `target` | заклинания, силы героя, боевые кличи | кого выбирает игрок: `anyCharacter`, `anyMinion`, `enemyCharacter`, `enemyMinion`, `friendlyCharacter`, `friendlyMinion`. С фильтром: `{ "type": "anyMinion", "where": { "race": "murloc" } }`. С условием — цель выбирается, только если оно выполнено: `{ "type": "anyCharacter", "if": "combo" }` (SI:7 Agent) |
| `chooseOne` | все | «Выберите эффект»: id карт-вариантов, см. ниже |
| `chooseBoth` | с `chooseOne` | что делает карта, когда выбраны оба варианта (Fandral Staghelm), если это не просто оба варианта подряд |
| `effects` | заклинания, силы героя | список действий |
| `battlecry` | существа, оружие | список действий при розыгрыше из руки |
| `deathrattle` | существа, оружие | список действий при смерти |
| `triggers` | существа, оружие, секреты, силы героя | см. ниже |
| `auras` | существа | см. ниже |
| `heroPower` | герои | id силы героя |
| `handTriggers` | карты в руке | триггеры, которые работают, пока карта в руке (камни-заклинания, Corridor Creeper) |
| `castWhenDrawn` | заклинания | «Применяется при взятии»: после срабатываний «когда вы берёте карту» карта применяется бесплатно. «Возьмите карту» в 2017 году напечатано в тексте карты (ключевым словом стало в патче 12.2), поэтому `draw` пишется в её эффектах: так карта тянет и тогда, когда её применяет что-то другое (Grand Archivist). При полной руке карта сгорает без эффекта (Spider Ambush!) |
| `deckTriggers` | карты в колоде | триггеры, которые работают, пока карта в колоде (Patches the Pirate) |
| `onDiscard` | существа, заклинания, оружие | список действий, когда карту сбрасывают из руки (Silverware Golem) |
| `costModifiers` | карты в руке | изменение своей стоимости, см. «Стоимость» |
| `costAuras` | существа | изменение стоимости карт в руке, пока существо на столе |
| `requires` | заклинания | без этого карту нельзя разыграть: `{ "enemyMinions": 2 }` (Forked Lightning), `{ "minions": 2 }` (Brawl), `{ "weapon": true }` (Deadly Poison) |
| `quest` | заклинания | Задание: `{ "goal": 5, "reward": "UNG_116t" }`, см. «Задания, К'Тун, спящие существа» |
| `startsDormant` | существа | входит в игру спящим (The Darkness, Nether Portal) |
| `playerAuras` | существа | правила для игрока, пока существо на столе: см. ниже |
| `attacksOnlyAfterHero` | существа | атакует, только если ваш герой атаковал на этом ходу (Silithid Swarmer) |
| `attackEqualsHealth` | существа | атака всегда равна здоровью (Lightspawn) |
| `elusiveToEnemies` | существа | целью заклинаний и сил героя его может выбрать только владелец (Shimmering Courser) |
| `unlimitedAttacks`, `cantAttackHeroes`, `loseAttackVsMinions`, `attackFromArmor` | оружие | атак сколько угодно (Fool's Bane); нельзя атаковать героев; атака по существу стоит 1 атаки вместо прочности (Gorehowl); атака равна броне (Bladed Gauntlet) |
| `remembersKills` | оружие | запоминает убитых им существ, даже ударом, от которого ломается (Frostmourne) |
| `unplayable` | любая | карту нельзя разыграть, она только превращается в другие (Shifting Scroll) |
| `keepsEnchantments` | оружие | бонусы атаки и ключевые слова сохраняются, когда оружие возвращается в руку или колоду (Kingsbane) |
| `shiftsInHand` | карты в руке | фильтр: каждый ход в руке превращается в случайную подходящую карту (Shifter Zerus: `{ "type": "minion" }`) |
| `identifyInHand` | карты в руке | id вариантов: попав в руку, карта становится одним из них (Unidentified Maul) |
| `startOfGame` | карты в колоде | действия в начале партии, до стартовой руки (Prince Malchezaar) |

Если у карты есть `target`, хотя бы одно действие должно использовать `"to": "target"`,
и наоборот: загрузчик проверит. Боевой клич без доступных целей просто не срабатывает,
а заклинание без целей нельзя разыграть.

## Действия

Каждое действие — объект с полем `do`. Любому действию можно добавить условие `"if"`.

| `do` | Поля | Пример |
|---|---|---|
| `damage` | `amount`, `to` | `{ "do": "damage", "amount": 6, "to": "target" }` |
| `damage` | `amount`, `to`, `per`, `amountMax` | `per` — умножить на счётчик (Spectral Pillager); `amountMax` — случайно от `amount` до `amountMax` для каждой цели (Lightning Storm) |
| `damage` | `amountFrom`, `to` | урон, равный атаке: `targetAttack` — выбранной цели (Shadowflame), `selfAttack` — источника (Sergeant Sally), `heroAttack` — вашего героя (Savagery); `eventAmount` — урону/лечению/броне из события триггера (Eye for an Eye), `eventSubjectAttack`. Урон заклинаний не добавляется |
| `splitDamage` | `amount`, `among`, `each`, `amountFrom` | Arcane Missiles: `{ "do": "splitDamage", "amount": 3, "among": "enemyCharacters" }`; с `each` — `amount` снарядов по `each` урона (Greater Arcane Missiles); `amountFrom: selfAttack` — столько, какова атака источника (C'Thun) |
| `heal` | `amount` или `amountFrom`, `to`, `per` | с `per` — за каждый (Cult Apothecary: `"per": "enemyMinions"`), счётчики как в «Стоимости»; `amountFrom: eventAmount` — сколько было в событии (Hallazeal) |
| `destroy` | `to` | |
| `buff` | `attack`, `health`, `to`, `thisTurn`, `per`, `perWhere` | `thisTurn: true` — атака только до конца хода; `per` — умножить на счётчик (Twilight Drake: `"health": 1, "per": "otherCardsInHand"`) |
| `giveKeywords` | `keywords`, `to` | `{ "do": "giveKeywords", "keywords": ["taunt"], "to": "target" }` |
| `freeze` | `to` | |
| `silence` | `to` | |
| `draw` | `count`, `player`, `where`, `lowestCost` | с `where` — случайная подходящая карта из колоды («возьмите мурлока») |
| `discard` | `count`, `player` | случайные карты |
| `gainMana` | `amount`, `player` | мана только на этот ход |
| `gainManaCrystals` | `amount`, `empty`, `player` | кристаллы маны; заполненные дают `amount` доступной маны даже при лимите 10 кристаллов (Twig, Nourish); `empty: true` — пустые без восстановления маны (Wild Growth) |
| `gainArmor` | `amount` или `amountFrom`, `player`, `per` | `amountFrom` как у `damage`, плюс `enemyWeaponAttack` (Gluttonous Ooze), `eventCost` (Arcane Artificer), `armor` |
| `summon` | `card`, `count`, `player`, `per` | клич ставит справа от существа, предсмертный хрип — на его место |
| `summonRandom` | `where`, `count`, `player` | случайное коллекционное существо по фильтру |
| `summonCopy` | `to`, `count` | точная копия (статы, баффы, урон) рядом с оригиналом |
| `recruit` | `where`, `count` | вербовка: случайное подходящее существо из колоды на стол |
| `addToHand` | `card`, `count`, `player`, `thisTurnOnly` | `thisTurnOnly` — карта исчезает из руки в конце хода |
| `addRandomToHand` | `where`, `count`, `player` | случайная коллекционная карта по фильтру |
| `copyToHand` | `to`, `player`, `count`, `cost`, `costChange`, `attack`, `health` | копия карты существа в руку (или заклинания из события — Mana Bind); `cost` — стоит ровно столько, `attack`/`health` — такого размера (Sonya Shadowdancer: 1/1 за 1) |
| `shuffleIntoDeck` | `card`, `to`, `count`, `player` | `to` — копия напечатанного определения выбранного существа без баффов; без `to` и `card` — сама карта-источник |
| `transform` | `card`, `to` | превращение (Polymorph, Hex) |
| `returnToHand` | `to`, `costChange`, `cost` | вернуть существо в руку владельца; `costChange` — дешевле/дороже (Shadowstep, Freezing Trap), `cost` — ровно (Grumble) |
| `destroy` | `to`, `remember` | с `remember: true` существо запоминает, кого уничтожило |
| `summonRemembered` | `count` | призвать запомненных (Carnivorous Cube) |
| `equipWeapon` | `card` | |
| `destroyWeapon` | `player` | по умолчанию оружие противника |
| `buffWeapon` | `attack`, `durability`, `player` | прочность может уменьшаться (Bloodsail Corsair) |
| `summonFromHand` | `where`, `count`, `player` | случайное подходящее существо из руки на стол (Skull of the Man'ari; `player: enemy` — Dirty Rat) |
| `resurrect` | `from`, `where`, `random`, `distinct`, `attack`, `health` | призвать погибших (`from: died`) или сброшенных (`from: discarded`) в этом матче существ игрока. Без `random` — всех по порядку (Bloodreaver Gul'dan), с `random: 1` — одно случайное (Cruel Dinomancer); `distinct` — разных (Diamond Spellstone); `attack`/`health` — такого размера (Twilight's Call) |
| `summonThis` | — | призвать саму карту-источник (для `onDiscard`; из `deckTriggers` карта выходит из колоды) |
| `changeControl` | `to`, `player`, `untilEndOfTurn` | забрать существ себе (Mind Control); `player: enemy` — отдать противнику (Treachery); `untilEndOfTurn: true` — до конца хода, может сразу атаковать (Shadow Madness). Если стол полон, существо уничтожается |
| `destroyAtTurnStart` | `to` | уничтожить в начале вашего следующего хода (Corruption); немота снимает |
| `destroyManaCrystals` | `amount`, `player` | уничтожить кристаллы маны (Felguard) |
| `mill` | `count`, `player` | уничтожить верхние карты колоды; по умолчанию противника (Gnomeferatu) |
| `transformInHand` | `card`, `after`, `byOverload`, `byAmount` | карта в руке превращается в другую (улучшение камня-заклинания); `after: 4` — только на четвёртый раз (Diamond Spellstone); `byAmount` — считать количество из события: броню, лечение (Jasper, Pearl Spellstone) |
| `becomeCopy` | `of` | существо-источник становится точной копией (Faceless Manipulator) |
| `triggerDeathrattle` | `to` | вызвать предсмертный хрип без смерти (Spiritsinger Umbra) |
| `replaceHero` | `card` | заменить героя картой героя: её здоровье и сила героя (Lord Jaraxxus). Существо-источник уходит со стола без смерти |
| `discover` | `where`, `classes`, `from`, `summon`, `cast`, `buffAttack`, `buffHealth` | Раскопка: игрок выбирает одну из трёх карт. По умолчанию — коллекционные карты своего класса и нейтральные; `classes` — другие классы (Kabal Courier). `from`: `deck` (взять из колоды), `deckCopy` (копия карты из колоды, Shadow Visions), `enemyDeckCopy`, `graveyard` (погибшие ваши существа). `summon: true` — призвать вместо руки (Free From Amber); `cast: true` — разыграть заклинание со случайными целями (Tortollan Primalist) |
| `adapt` | `to`, `times` | Адаптация: одна из трёх случайных адаптаций для всех выбранных существ (по умолчанию `self`) |
| `giveDeathrattle` | `to`, `effects` | дать предсмертный хрип (Soul of the Forest, Spikeridged Steed); немота снимает |
| `summonJade` | `count`, `player` | следующий нефритовый голем: 1/1, 2/2, ... (токены — группа `jadeGolems`) |
| `counter` | — | в секрете на `spellCast`: заклинание противника не срабатывает (Counterspell); отменяются только перегрузка и текст |
| `giveImmune` | `to` | неуязвимость до конца хода (Ice Block, Deathspeaker) |
| `redirectAttack` | `to`, `random` | в секрете на `attack`: новая цель атаки (Noble Sacrifice: `"to": "lastSummoned"`) |
| `unlockOverload` | — | снять Перегрузку (Lava Shock) |
| `refreshMana` | — | восстановить кристаллы маны (Kun) |
| `setStats` | `attack`, `health`, `to` | задать атаку и/или здоровье, сбросив баффы (Humility, Equality, Sunkeeper Tarim) |
| `swapStats` | `to` | поменять атаку и здоровье местами (Crazed Alchemist) |
| `doubleAttack`, `doubleHealth` | `to` | удвоить атаку (Blessed Champion) или здоровье (Divine Spirit) |
| `buffHand` | `attack`, `health`, `where`, `random` | бафф существ в руке; существо сохраняет его на столе (Grimestreet Outfitter, Don Han'Cho: `"random": 1`) |
| `buffDeck` | `attack`, `health`, `where` | бафф существ в колоде (Prince Keleseth) |
| `replaceHeroPower` | `card` | новая сила героя (Vilefin Inquisitor) |
| `resummon` | `to`, `attack`, `health` | призвать новую копию карты существа (Redemption: `"to": "eventSubject", "health": 1`; Desperate Stand — `self` в предсмертном хрипе) |
| `loseKeywords` | `keywords`, `to` | снять ключевые слова (Streetwise Investigator) |
| `changeCost` | `amount` | изменить стоимость самой карты (в `handTriggers`: Corridor Creeper) |
| `refreshHeroPower` | — | силу героя можно использовать снова (Auctionmaster Beardo) |
| `copyFromDeck`, `copyFromHand` | `count`, `player`, `where` | копии случайных карт из колоды/руки (по умолчанию противника) в вашу руку (Thoughtsteal, Mind Vision) |
| `summonFromDeckCopy` | `player`, `attack`, `health` | призвать копию случайного существа из колоды (Mindgames: `player: enemy`; Shadow Essence: 5/5) |
| `nextCost` | `where`, `amount` или `setTo`, `player`, `nextTurn`, `uses`/`allCards` | следующая подходящая карта на этом ходу стоит меньше (Preparation: `-3`) или ровно `setTo` (Kirin Tor Mage: секрет за 0) |
| `grantKeywords` | `keywords`, `where` | ваши подходящие существа получают ключевые слова до конца игры (Frost Lich Jaina) |
| `giveWeaponKeywords` | `keywords` | ключевые слова вашему оружию (Envenom Weapon, Leeching Poison) |
| `loseImmune` | `to` | снять неуязвимость (Candleshot — только на время атаки) |
| `destroySecrets` | `player` | уничтожить секреты (Flare) |
| `summonOneOf` | `cards`, `count`, `all` | призвать случайную из этих карт (Animal Companion) или все (`all: true`) |
| `addOneOf` | `cards`, `count`, `player` | случайную из этих карт в руку (токсины Xaril) |
| `attack` | `to` | источник сразу атакует, вне обычных правил (Swamp King Dred, Kobold Barbarian) |
| `cantAttackHeroes` | `to` | на этом ходу может атаковать только существ (Charge, Charged Devilsaur) |
| `transformRandom` | `to`, `costChange`, `cost` | превратить в случайное существо дороже/дешевле (Evolve, Devolve) или ровно `cost` (Lotus Illusionist) |
| `changeCostInHand` | `where`, `amount`, `player` | изменить стоимость карт в руке (Fire Plume Harbinger; Bring It On! — у противника) |
| `returnNextTurn` | — | копия этой карты вернётся в руку в начале следующего хода (Headcrack) |
| `extraAttack` | `to` | может атаковать ещё раз на этом ходу (Giant Sand Worm) |
| `buffCthun` | `attack`, `health`, `taunt` | бафф вашего К'Туна «где бы он ни был»: на столе, в руке, в колоде и будущих копий |
| `questProgress` | `amount` | в триггерах задания: шаг к цели |
| `goDormant`, `awaken` | `card`, `player` | источник засыпает; `awaken` будит спящих с этим id (свечи The Darkness: `"card": "LOOT_526", "player": "enemy"`), без `card` — сам источник |
| `thisTurn` | `trigger` | триггер вашему герою до конца хода (Stampede) |
| `giveTrigger` | `to`, `trigger` | дать существу триггер; он работает на того, кто его дал (Blessing of Wisdom) |
| `giveSpellDamage` | `amount`, `to` | +N к урону заклинаний существу (Tuskarr Fisherman, Ancient Mage) |
| `castRandomSpell` | `where`, `count`, `per` | разыграть случайные заклинания со случайными целями (Servant of Yogg-Saron) |
| `extraTurn` | `player`, `afterNextTurn` | дополнительный ход (Time Warp); `afterNextTurn` — после следующего своего хода (Temporus) |
| `setHeroPowerCost` | `cost`, `thisPowerOnly` | сила героя стоит столько до конца игры (Raza); с `thisPowerOnly: true` стоимость теряется при замене силы (Genn) |
| `upgradeHeroPower` | `upgrades`: список `{ "from": id, "to": id }` | заменить совпавшую базовую силу улучшенной; обе ссылки должны вести к силам героя, данные которых загружены (Baku) |
| `nextCostsHealth` | `where` | следующая подходящая карта на этом ходу стоит здоровья вместо маны (Cho'gall, Seadevil Stinger) |
| `thisTurnRule` | `rule` | правило игрока до конца хода: `healingDamages` (Embrace the Shadow), `minionsSurvive` (Commanding Shout) |
| `buffThisCard` | `attack`, `health` | в `handTriggers`: карта растёт в руке (Blubber Baron) |
| `doubleNextBattlecry` | — | следующий боевой клич на этом ходу срабатывает дважды (Murmuring Elemental) |
| `redirectSpell` | `to` | в секрете на `spellText`: заклинание уходит в новую цель (Spellbender: `lastSummoned`) |
| `heroStealth` | — | маскировка вашего героя до вашего следующего хода (Valeera the Hollow) |
| `stealAtTurnStart` | `to` | забрать существо в начале вашего следующего хода (Embrace Darkness) |
| `minionsAreFiveFive` | — | ваши существа 5/5 до конца игры (Crystal Core) |
| `script` | `name`, `to`, `cards`, `groups` | код на C# для уникальных карт, см. `CardScripts`; `"to": "target"`, если скрипт использует цель. Токены и варианты скрипта — в данных: `cards` (id по порядку, описанному у скрипта) и `groups` (имена групп); загрузчик проверяет их число и что такие карты есть (`{ "do": "script", "name": "shadowform", "cards": ["EX1_625t", "EX1_625t2"] }`). Встроенные скрипты — в `BuiltInScripts` (EffectSpec.cs и RareScripts.cs: Yogg-Saron, Kazakus, Build-A-Beast, King Togwaggle...) |

Случайные карты (`summonRandom`, `addRandomToHand`) берутся из коллекционных
реализованных карт игры, а если задан формат партии — только из него.

Урон от заклинаний (`damage`, `splitDamage` у карт типа `spell`) автоматически
усиливается Spell Damage.

**`to` / `among`** — на кого действует:
`target` (выбранная цель, по умолчанию), `self` (само существо или герой
заклинателя), `eventSubject` (в триггере — тот, с кем случилось событие),
`friendlyHero`, `enemyHero`, `bothHeroes`, `allCharacters`, `allOtherCharacters`,
`allMinions`, `allOtherMinions`,
`enemyCharacters`, `enemyMinions`, `friendlyCharacters`, `friendlyMinions`,
`otherFriendlyMinions`, `adjacent`, `adjacentToTarget`, `targetAndAdjacent` (Cone of Cold),
`targetAndFriendlyHero` (цель и ваш герой в одном шаге, Spirit Bomb),
`adjacentToAttacker`, `adjacentToDefender`, `randomEnemyMinion`, `randomEnemyCharacter`,
`randomFriendlyMinion`, `randomOtherFriendlyMinion`, `otherEnemyCharacters` (враги, кроме
выбранной цели — Swipe), `attacker` и `defender` (во время объявления атаки),
`lastSummoned` (последнее призванное существо).

**`player`** — `friendly` (по умолчанию), `enemy`, `both`.

Вместо строки можно указать объект с фильтром и случайным выбором:

```json
"to": { "from": "enemyMinions", "where": { "maxAttack": 2 }, "random": 1 }
```

### Фильтры (`where`)

Фильтр работает и для существ на столе, и для карт (в руке, колоде, случайном
пуле). Все указанные поля должны совпасть:
`race`, `notRace`, `type`, `class`, `rarity`, `cost`, `minCost`, `maxCost`,
`attack`, `minAttack`, `maxAttack`, `minHealth`, `maxHealth`, `keywords` (все из списка),
`damaged`, `frozen`, `hasDeathrattle`, `hasOverload`, `hasBattlecry`, `id` (именно эта карта: `{ "id": "CS2_101t" }` — Silver Hand Recruit),
`notId` (кроме этой карты — Ysera Awakens), `set` (из этого набора — Un'Goro Pack: `"UNGORO"`).

`draw` с `where` и `lowestCost: true` берёт случайную карту среди самых дешёвых
подходящих карт в колоде. Учитываются индивидуальные изменения стоимости;
ауры для карт в руке не влияют на выбор. Без совпадения нет добора/усталости.

### Условия (`if`)

Строкой: `targetDied`, `hasWeapon`, `enemyHasWeapon`, `isMyTurn`, `isEnemyTurn`,
`damaged` (источник повреждён — для Исступления), `noDuplicatesInDeck` (в колоде
нет повторяющихся карт — Krul, Kazakus), `combo` (до этой карты на этом ходу
разыграна другая), `hasSecret`, `overloaded`, `enemyFrozen`,
`defenderDied`, `attackedMinion`, `attackedHero` (в триггерах `afterAttack`: «атакует и убивает существо»),
`selfAlive` (источник жив — «...и выживает»), `heroHealedThisTurn` (Happy Ghoul),
`heroDamagedThisTurn` (герой получил урон за текущий ход, включая броню; предотвращённый урон не считается),
`minionDiedThisTurn` (за текущий ход погибло любое существо),
`hasSpellDamage` (Spirit Claws), `eventStartedInDeck` (карта события была в колоде с начала партии),
`eventOtherClass` (карта события другого ненейтрального класса относительно текущего героя),
`eventWasRightmost` (карта события занимала крайний правый слот руки перед розыгрышем).

Объектом с одним ключом:

| Условие | Смысл |
|---|---|
| `{ "holding": { "race": "dragon" } }` | в руке есть подходящая карта |
| `{ "deckCostParity": { "parity": "odd", "starting": true } }` | все напечатанные стоимости нечётные (`even` — чётные, включая 0); `starting: true` проверяет исходную колоду до стартовых эффектов и добора, без него — оставшуюся колоду |
| `{ "control": { "min": 2, "other": true } }` | под вашим контролем не меньше N подходящих существ (`other` — не считая себя); остальные поля — фильтр |
| `{ "enemyControls": { "keywords": ["taunt"] } }` | то же у противника |
| `{ "playedLastTurn": { "race": "elemental" } }` | на прошлом ходу вы разыграли подходящую карту |
| `{ "handSize": { "max": 0 } }`, `{ "enemyHandSize": { "min": 6 } }` | размер руки |
| `{ "target": { "race": "beast" } }` | выбранная цель подходит («если это зверь...»); `"friendly": true/false` — и она ваша/чужая (Demonfire) |
| `{ "heroHealth": { "max": 15 } }` | здоровье вашего героя в пределах (`min`, `max`, `player`) — Hooked Reaver |
| `{ "discardedThisGame": { "min": 3 } }` | вы сбросили не меньше N подходящих карт за матч |
| `{ "self": { "minAttack": 2 } }` | источник подходит под фильтр (Meanstreet Marshal) |
| `{ "deckHasNo": { "cost": 2 } }` | в колоде нет подходящих карт (Prince Keleseth) |
| `{ "playedThisTurn": { "type": "spell", "minCost": 5 } }` | на этом ходу вы разыграли подходящую карту; `min`/`max` — сколько (Dragon Soul: `"min": 2, "max": 2` перед третьим заклинанием) |
| `{ "armor": { "min": 3 } }`, `{ "manaCrystals": { "min": 10 } }` | броня героя, число кристаллов маны |
| `{ "chance": 50 }` | случайно, в 50% случаев (Nat Pagle) |
| `{ "weaponAttack": { "min": 3 } }` | атака вашего оружия (Luckydo Buccaneer) |
| `{ "cthun": { "minAttack": 10 } }` | у вашего К'Туна (где бы он ни был) не меньше 10 атаки |
| `{ "died": { "id": "OG_280" } }` | ваше подходящее существо погибало в этом матче (Doomcaller) |
| `{ "castOn": { "type": "minion", "friendly": true } }` | в триггерах на заклинание: оно было сыграно на подходящую цель; `"self": true` — на владельца триггера (The Voraxx) |
| `{ "all": [ ..., ... ] }` | выполнены все условия списка (Icy Touch: `["targetDied", { "target": { "type": "minion" } }]`) |
| `{ "not": ... }` | отрицание любого условия |

## Триггеры

```json
"triggers": [
  { "on": "damageTaken", "scope": "self", "effects": [ { "do": "draw" } ] }
]
```

`on` — событие. Оно же задаёт, **когда** срабатывает карта (фазу розыгрыша или атаки), поэтому
выбирается по тому, как карта работает в Hearthstone, а не только по словам на ней
(подробно — свод правил `claude/rules.md` в документах проекта):

| Событие | Когда | Примеры |
|---|---|---|
| `cardPlayed`, `spellCast` | розыгрыш карты / заклинания, до её эффекта (одна очередь) | Questing Adventurer, Mana Wyrm, Counterspell |
| `afterPlay` | фаза «после розыгрыша»: вместе с `minionPlayed` / `afterSpellCast`, до `minionSummoned`; предмет события — карта | Stargazer Luna |
| `afterCardPlayed` | позднее событие после разрешения карты, смертей и записи в историю | Thunderhead, Rat Trap |
| `cardShuffled` | карта помещена в колоду; `scope` относится к владельцу колоды, `by` — к игроку, который замешивает | Augmented Elekk |
| `spellText` | начало текста заклинания, после всех `spellCast`; не для отменённого | Spellbender |
| `summoned` | «всякий раз, когда вы призываете»: в конце фазы, где существо появилось; для разыгранного — до его боевого клича | Starving Buzzard, Murloc Tidecaller |
| `minionPlayed` | «после того как вы разыграли существо», после боевого клича | Snipe, Mirror Entity, Repentance |
| `minionSummoned` | «после того как вы призвали существо»: для разыгранного — после `minionPlayed`, для призванного эффектом — сразу | Knife Juggler, задания |
| `afterSpellCast` | после заклинания, его смертей и хрипов | Wild Pyromancer |
| `proposedAttack` (атакующий), `proposedAttacked` (тот, кого атакуют) | подготовка атаки: могут сменить цель или остановить атаку; смена цели — новая подготовка | Freezing Trap, Noble Sacrifice / Explosive Trap, Misdirection, Ice Barrier |
| `attack` (атакующий), `attacked` (финальная цель) | после всей подготовки, когда цель известна | Truesilver Champion, Blessing of Wisdom |
| `afterAttack` | после урона в бою | Bear Trap, Cave Hydra, Knuckles |
| `damageTaken`, `healed`, `armorGained`, `divineShieldLost`, `frozen`, `cardDrawn`, `discarded`, `secretRevealed`, `weaponEquipped`, `weaponDestroyed` | сразу после события | Acolyte of Pain, Armorsmith |
| `minionDied` | фаза смертей | Cult Master |
| `turnStart`, `turnEnd` | начало / конец хода | |
| `fatalDamage` | только для секретов: герой вот-вот получит смертельный урон | Ice Block |

`where` — фильтр того, с кем случилось событие: Murloc Tidecaller слушает
`"on": "summoned", "scope": "otherFriendlyMinion", "where": { "race": "murloc" }`.

`scope` — чьи события слушать (по умолчанию `friendly`): `self`, `friendly`,
`otherFriendly`, `enemy`, `any`, `otherAny`, а также варианты только для
существ: `friendlyMinion`, `otherFriendlyMinion`, `enemyMinion`, `anyMinion`; и
`friendlyHero` — только ваш герой.

Триггеры бывают не только у существ и оружия: у силы героя (Voidform), у карты
в руке (`handTriggers`) и в колоде (`deckTriggers`), у секрета (см. ниже).

`by` — чьё было то, что вызвало событие (для `damageTaken` — источник урона):
`friendly` или `enemy`. «Урон от ваших же карт» у камня-заклинания:

```json
"handTriggers": [ { "on": "damageTaken", "scope": "friendlyHero", "by": "friendly",
                    "effects": [ { "do": "transformInHand", "card": "LOOT_043t2" } ] } ]
```
Для `turnStart`/`turnEnd` `friendly` означает «в начале/конце вашего хода».

Для существ, заклинаний и оружия `"on": "overkill"` означает «Сверхурон». По умолчанию
`scope` равен `any`. На ходу владельца урон должен превысить оставшееся
здоровье живого существа. Движок проверяет это при нанесении урона и
ставит эффект в общую очередь события урона. Для оружия учитывается
только удар героя этим оружием, включая последнюю единицу прочности.
Для заклинания с массовым уроном каждая подходящая цель даёт отдельное
срабатывание. Учитывается здоровье фактического получателя после перенаправления.

Ещё поля триггера:

- `byThis: true` — событие вызвал сам владелец триггера (для оружия — ваш герой): «когда это
  существо наносит урон» (Alley Armorsmith, Ice Breaker);
- `byCard: true` — событие вызвала карта, а не сила героя (Amethyst Spellstone: Life Tap не считается);
- `causeWhere` — фильтр причины события: «когда ваши заклинания наносят урон» —
  `"by": "friendly", "causeWhere": { "type": "spell" }` (Hallazeal);
- `if` — условие срабатывания: проверяется прямо перед тем, как триггер срабатывает, а не когда
  он встаёт в очередь (как в Hearthstone: Cult Master + Voidcaller). Секрет с невыполненным `if`
  не раскрывается (Spellbender: только заклинания на существ, пока есть место);
- `whileDormant: true` — триггер работает, только пока существо спит (Sherazin, Nether Portal).

Исключения из правил очереди. Каждое требует `"exception"` — id исключения из списка ниже,
иначе карта не загрузится:

- `queueIf` — условие постановки: проверяется, когда триггер встаёт в очередь, и ещё раз перед
  срабатыванием. Не вставший в очередь триггер не сработает, даже если условие потом выполнится;
- `priority: "last"` — триггер встаёт после всех остальных триггеров своего игрока на это событие
  (доминирующий игрок всё равно идёт первым).

```json
"triggers": [ { "on": "minionDied", "scope": "friendlyMinion", "priority": "last",
                "queueIf": { "not": { "control": { "min": 7 } } }, "exception": "E1, E13",
                "effects": [ { "do": "resummon", "to": "eventSubject", "health": 1 } ] } ]
```

### Исключения

| id | Карты | Что особенного |
|---|---|---|
| E1 | Redemption | в очереди смерти всегда последняя: `priority: "last"` |
| E13 | Redemption, Getaway Kodo, Alarm-o-Bot (и Avenge, Effigy, Duplicate, Iron Sensei, Chillmaw вне Стандарта 2017) | условие проверяется и при постановке в очередь, и при срабатывании: `queueIf` |

Источник — Advanced rulebook на вики Hearthstone, разделы «Avenge, Redemption and Effigy» и
«Trigger conditions and Queuing conditions».

Количество из события (урон, лечение, броня) доступно действиям через `"amountFrom": "eventAmount"`.

Триггеры и предсмертные хрипы выполняются по очереди после текущего действия,
как в Hearthstone: Knife Juggler бросает нож уже после боевого клича.

## Ауры

```json
"auras": [ { "attack": 1, "health": 0, "to": "otherFriendlyMinions" } ]
```

Аура может давать ключевые слова (`"keywords": ["charge"]`), действовать только на
подходящих (`"to": { "from": "otherFriendlyMinions", "where": { "race": "murloc" } }`)
и только пока выполнено условие (`"while"`). Исступление:
`{ "attack": 3, "to": "self", "while": "damaged" }`.

`per` и `perWhere` умножают бонус на счётчик из «Стоимости» (Blood-Queen Lana'thel:
`{ "to": "self", "attack": 1, "per": "discardedThisGame" }`). `weaponAttack` даёт атаку
вашему оружию (Spiteful Smith: `{ "weaponAttack": 2, "while": "damaged" }`). Ауры бывают
и у оружия — тогда `attack` относится к самому оружию (Spirit Claws:
`{ "attack": 2, "while": "hasSpellDamage" }`).

Аура действует, пока существо на столе и не под немотой. Случайные селекторы
и `target` в аурах нельзя. Когда аура со здоровьем пропадает, текущее здоровье
сохраняется, если помещается в новый максимум.

Ауры пересчитываются не сразу, а в определённые моменты, как в Hearthstone (Advanced
rulebook, Rule 4): в конце внешней фазы (до и после шага призыва, перед проверкой смертей),
при призыве существа, в начале хода и при немоте. Поэтому посреди фазы бонус от ушедшего
существа ещё действует, исступление начинается и кончается при пересчёте, а разыгранное
существо начинает давать ауру только после фазы розыгрыша, перед боевым кличем.

### Правила игрока (`playerAuras`)

Пока существо на столе (не спит и не под немотой), для его владельца действует правило.
Эти ауры («прочие») пересчитываются после проверки смертей и при призыве: смертельно
раненая Auchenai ещё действует, а убитая перестаёт до хрипов. Правила:
`chooseBoth` (Fandral Staghelm), `heroImmuneOnYourTurn` (Violet Illusionist),
`weaponKeepsDurability` (Runeforge Haunter), `heroElusive` (Kobold Monk),
`endOfTurnTwice` (Drakkari Enchanter), `doubleSpellAndPower` (Prophet Velen; складывается),
`healingDamages` (Auchenai Soulpriest), `heroPowerFreezes` (Ice Walker). Два правила
действуют на обоих игроков: `heroPowersDisabled` (Mindbreaker) и `randomTargets`
(Mayor Noggenfogger).

## Задания, К'Тун, спящие существа

**Задание** — заклинание с `quest` и триггерами, которые двигают прогресс:

```json
{ "id": "UNG_116", "type": "spell", "quest": { "goal": 5, "reward": "UNG_116t" },
  "triggers": [ { "on": "minionSummoned", "scope": "friendlyMinion", "where": { "minAttack": 5 },
                  "effects": [ { "do": "questProgress" } ] } ] }
```

Задание одно на игрока, его прогресс видят оба. Триггеры задания работают на обоих
ходах; по достижении цели награда идёт в руку.

**К'Тун** — карты группы `cthun`. `buffCthun` копит бонусы у игрока и применяет их
ко всем его К'Тунам — на столе, в руке, в колоде и к тем, что появятся позже. Боевой
клич самого К'Туна — `splitDamage` с `"amountFrom": "selfAttack"`.

**Спящее существо** (`startsDormant`, `goDormant`) не атакует, его нельзя выбрать
целью, атаковать, повредить или затронуть эффектами; ауры не действуют. Работают
только его триггеры с `whileDormant`. Будит его `awaken`.

## Выбор игрока: муллиган, Раскопка, Адаптация, «Выберите эффект»

Решения, которые принимает игрок, движок спрашивает через `GameSetup.Choices`
(`IPlayerChoices`): муллиган в начале партии и выбор посреди эффекта
(Раскопка, Адаптация). Ответы записываются в лог (`MulliganDone`, `ChoiceMade`).
По умолчанию (`RandomChoices`) рука оставляется, варианты выбираются случайно;
для тестов есть `ScriptedChoices`, CLI спрашивает в консоли.

При муллигане новые карты берутся раньше, чем старые замешиваются обратно, —
вернуть ту же карту нельзя. Монетку второй игрок получает после муллигана.

«Выберите эффект» — это не вопрос посреди эффекта, а часть розыгрыша:
`PlayCard(card, target, position, option)` и `UseHeroPower(target, option)`.
Варианты — отдельные карты (обычно заклинания с `target` и `effects`), их список
даёт `game.GetOptions(card)`:

```json
{ "id": "EX1_154", "type": "spell", "chooseOne": ["EX1_154a", "EX1_154b"] },
{ "id": "EX1_154a", "type": "spell", "target": "anyMinion", "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] }
```

У существ с выбором эффекта `self` в вариантах — само существо
(Druid of the Claw: `{ "do": "transform", "card": "EX1_165t1", "to": "self" }`).

С Fandral Staghelm срабатывают оба варианта подряд. Существо, которое превращает себя, так не
может (второе превращение — уже не того существа), поэтому у таких карт есть `chooseBoth` —
общая форма с лучшими статами и обоими свойствами, как в Hearthstone:
`"chooseBoth": [ { "do": "transform", "card": "OG_044a", "to": "self" } ]` (4/6, Рывок и Провокация).

Адаптации — тоже карты (группа `adaptations`: `UNG_999t2`...`UNG_999t14`), у них
`"target": "anyMinion"`: цель — адаптирующееся существо.

## Секреты, Перегрузка, Комбо, нефритовые големы

Секрет — заклинание с ключевым словом `secret` (приходит из данных). При розыгрыше
оно уходит в зону секретов (до 5, без повторов), его `triggers` работают только в
ход противника и срабатывают один раз:

```json
{ "id": "EX1_130", "type": "spell",
  "triggers": [ { "on": "proposedAttack", "scope": "enemy", "effects": [
    { "do": "summon", "card": "EX1_130a" }, { "do": "redirectAttack", "to": "lastSummoned" } ] } ] }
```

Перегрузка (`overload` из данных) блокирует кристаллы на следующий ход
(`Player.LockedMana`). Комбо — условие `"combo"`. Нефритовые големы растут у
каждого игрока отдельно (`Player.JadeGolems`).

## Стоимость

Цена на карте (`cost`) не меняется; сколько карта стоит сейчас, считает
`Game.GetCost`: сначала её собственные `costModifiers`, потом `costAuras`
существ на столе (по порядку розыгрыша). Стоимость не бывает меньше 0.

```json
"costModifiers": [ { "amount": -1, "per": "otherCardsInHand" } ]                // Mountain Giant
"costModifiers": [ { "amount": -2, "if": { "enemyControls": { "min": 3 } } } ]   // Second-Rate Bruiser
"costModifiers": [ { "setTo": 0, "if": "hasWeapon" } ]                           // «стоит (0), если...»
```

`per` (за каждый): `otherCardsInHand`, `enemyCardsInHand` (карты в руке противника), `minions` (все на столе), `heroDamage`
(урон вашего героя), `spellsCastThisGame`, `weaponAttack`, `weaponDurability`,
`enemyMinions`, `friendlyMinions` и `otherFriendlyMinions` (с `where`: Crystal Lion
считает Silver Hand Recruits), `secretsPlayedThisGame`, `selfAttack` (Rat Pack),
`cardsPlayedThisTurn` (Edwin VanCleef), `otherClassCardsPlayed`, `summonedThisGame`
(с `where` — Thing from Below считает тотемы), `overloadedThisGame`, `discardedThisGame`,
`playedLastTurn` (с `where` — Ozruk считает элементалей), `minionsDiedThisTurn` (Wicked Skeleton),
`armor`. Эти же счётчики
работают в `per` у `buff`, `damage`, `heal`, `gainArmor`, `summon`. Без `per` изменение применяется один раз.
У отдельной карты стоимость может меняться и сама (`changeCost` в `handTriggers`).

```json
"costAuras": [ { "amount": -2, "where": { "type": "minion" }, "minimum": 1 } ]   // Summoning Portal
"costAuras": [ { "amount": 1, "where": { "type": "minion" }, "player": "both" } ] // Mana Wraith
```

`player` — чьи карты: `friendly` (по умолчанию), `enemy`, `both`. `minimum` —
скидка не опускает цену ниже этого (если карта и так дешевле, цена не меняется).
`setTo` вместо `amount` — карты стоят ровно столько (Cloaked Huntress: секреты за 0).
`firstEachTurn: true` — только первая подходящая карта за ваш ход (Pint-Sized Summoner).
Немота выключает ауру.

## Сброс, кладбище, карты героев

Сброшенные карты запоминаются у игрока (`Discarded`), погибшие существа — на
кладбище (`Graveyard`). У сброшенной карты срабатывает `onDiscard`, затем
триггеры `discarded`.

Карта героя (`"type": "hero"` с `cost`) разыгрывается из руки: герой меняет
портрет и силу героя (её снова можно использовать на этом ходу), сохраняет
здоровье, получает `armor` и выполняет `battlecry`. У силы героя могут быть
ключевые слова: `"keywords": ["lifesteal"]` у Bloodreaver Gul'dan.

## Примеры

Существо с клич-целью:

```json
{ "id": "EX1_019", "name": "Shattered Sun Cleric", "type": "minion", "cost": 3, "attack": 3, "health": 2,
  "text": "Battlecry: Give a friendly minion +1/+1.", "target": "friendlyMinion",
  "battlecry": [ { "do": "buff", "attack": 1, "health": 1, "to": "target" } ] }
```

Заклинание с условием:

```json
{ "id": "EX1_302", "name": "Mortal Coil", "type": "spell", "class": "warlock", "cost": 1,
  "target": "anyMinion",
  "effects": [
    { "do": "damage", "amount": 1, "to": "target" },
    { "do": "draw", "if": "targetDied" }
  ] }
```

Больше примеров — во встроенных наборах.

## Импорт из HearthstoneJSON

[HearthstoneJSON](https://hearthstonejson.com) отдаёт данные карт для каждого
билда игры: `https://api.hearthstonejson.com/v1/{билд}/{язык}/cards.json`.
Билд `22611` — патч 10.0, выход Кобольдов и Катакомб (декабрь 2017); `23576` — патч 10.4
(март 2018). Каждому формату нужны данные его билда.

```bash
dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU
# -> cards-cache/hsjson-22611-ruRU.json
dotnet run --project engine/BrewStone.Cli -- import --format standard-2018-03 --lang ruRU
# -> cards-cache/hsjson-23576-ruRU.json (билд формата)
```

Импорт берёт из данных только напечатанное. Названия и тексты — на выбранном
языке. Для языков кроме `enUS` дополнительно скачивается английская версия:
по английскому тексту определяется, какие карты «ванильные».

Если API недоступно, файлы можно скачать вручную и сконвертировать:
`import --file cards.ruRU.json --english cards.enUS.json --build 22611 --lang ruRU`.

**Данные карт принадлежат Blizzard**, поэтому папка `cards-cache/` не попадает
в репозиторий: каждый импортирует данные себе сам.

### Как склеиваются слои

Файл данных подключается поверх карт с поведением:

```csharp
var (cards, report) = CardDatabase.Default.WithCardData(("hsjson.json", json));
```

- Карты, для которых у нас есть поведение, получают из данных название, стоимость,
  статы, текст, набор, редкость, расу и ключевые слова (кроме Freeze: в данных
  этот тег стоит и у заклинаний). Поведение остаётся нашим. Расхождения со
  значениями из наших файлов попадают в `report.Differences`.
- Карты, которых у нас нет, добавляются. Если у карты нет ничего, кроме статов
  и ключевых слов («ванильная» — Bloodfen Raptor, Sen'jin Shieldmasta), она сразу
  играбельна. Остальные помечаются как нереализованные: их нельзя класть в колоду.
- Токены, которые призывают эффекты, берутся из той же базы во время игры, поэтому
  у них тоже статы нужного билда.

Порядок подключения: сначала карты с поведением (`With`, `WithDirectory`),
потом данные (`WithCardData`).

В файлах данных запрещены поля поведения (`effects`, `battlecry`, `target`...),
зато есть поле `"vanilla": true`. Импортёр записывает в файл билд, из которого взяты
данные (`"build": "22611"`; в файлах старых импортов билд берётся из `source`). База
помнит его (`CardDatabase.DataBuild`); данные двух разных билдов смешать нельзя.

### Данные и поведение конкретного патча

Формат играется картами своего патча: поведение — как в этом патче, данные — из его билда.

```csharp
var cards = CardDatabase.ForFormat(format)              // поведение для патча формата
    .WithCardData(("hsjson.json", json)).Database;      // данные билда формата
```

`CardDatabase.Default` — встроенные карты для самого раннего патча, который моделирует движок
(10.0.0.22611). Партия с форматом (`GameSetup.Format`) не начнётся, если карты загружены для
другого патча или данные из другого билда: ошибка скажет, какой билд нужен.

Нерф, который меняет только напечатанное (стоимость, статы, ключевые слова), приходит с данными
билда, в файлах поведения ничего не нужно. Если менялось то, что карта делает (числа в эффектах,
сами эффекты), у карты есть `versions`:

```json
{ "id": "CFM_020", "name": "Raza the Chained", "type": "minion",
  "battlecry": [ { "do": "setHeroPowerCost", "cost": 0, "if": "noDuplicatesInDeck" } ],
  "versions": [ { "patch": "10.2.0.23180",
                  "battlecry": [ { "do": "setHeroPowerCost", "cost": 1, "if": "noDuplicatesInDeck" } ] } ] }
```

Версия заменяет перечисленные в ней поля целиком, начиная со своего патча. Версии идут по
порядку патчей и накладываются друг на друга: карта для патча — это основа плюс все версии
до этого патча включительно. `id`, `type` и `versions` в версии менять нельзя. При загрузке
проверяются все версии, а не только нужная текущему патчу. База из `CardDatabase.Empty`
версий не применяет (только основа); `CardDatabase.EmptyAt(патч)` — пустая база для патча.

### Отчёт о готовности

```bash
dotnet run --project engine/BrewStone.Cli -- report --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12 --list
```

Показывает, сколько карт формата уже реализовано, по наборам, и список карт,
которым ещё нужно поведение. Если наше поведение ссылается на карту, которой нет
в данных (например, неверный id токена), импорт не падает: такая карта остаётся
нереализованной, а отчёт показывает её в списке «Behaviour that doesn't fit this data».

## Форматы и колоды

Встроенные форматы — в `engine/BrewStone.Engine/Data/Formats/`:
`standard-2017-12` (стандарт на момент выхода Кобольдов, без Зала славы),
`standard-2018-03` (тот же стандарт в конце сезона, патч 10.4.0.23576: нерфы 10.2)
и `wild-2017-12`. Формат задаёт патч, билд для импорта, разрешённые наборы и запреты:

```json
{ "id": "standard-2017-12", "name": "…", "patch": "10.0.0.22611", "date": "2017-12-07",
  "build": "22611", "isDefault": true, "sets": ["CORE", "EXPERT1", "…"], "banned": ["EX1_284"] }
```

Незавершённые срезы имеют `isInDevelopment: true`: они доступны по явному id
через `GameFormat.Get` и отдельный список `GameFormat.InDevelopment`, но исключены
из `GameFormat.BuiltIn` (меню клиента и список сервера по умолчанию). Такой срез
не может иметь `isDefault: true`. Сейчас это `standard-witchwood-release` (23966);
его можно импортировать и исследовать через CLI, но его механики и карты ещё
не готовы полностью. Покрытие и дальнейшие задачи — в
[`year-of-raven-formats.md`](year-of-raven-formats.md).

`patch` обязателен: партия идёт по правилам Hearthstone этого патча (`Game.Rules`, класс
`RuleSet`). Правила, которые менялись от патча к патчу, — свойства `RuleSet`, движок читает их,
а не год. Сейчас движок моделирует патчи с 10.0.0.22611 до 12.0 невключительно. Формат другого патча не
запустится: ошибка перечислит изменения правил, которых в движке ещё нет. `build`, если он
указан, должен совпадать с последним числом патча. Формат с `isDefault` используется, когда
формат не выбран: билд для импорта по умолчанию, починка кодов колод.

Правила колоды (`DeckRules.Validate`): 30 карт, не больше 2 копий
(легендарных — 1), карты своего класса или нейтральные, разрешённые форматом,
реализованные.

Коды колод Hearthstone (`DeckCode`) работают через `dbfId`, поэтому для них
нужны импортированные данные. Можно вставить как сам код, так и весь текст
колоды из игры или гайда, со строками `### ...` и `# ...`:

```bash
dotnet run --project engine/BrewStone.Cli -- play --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12 --p1 <код колоды>
```

### Дополнения Ведьминого леса: ауры и завершение розыгрыша

`playerAuras: ["handMinionsHaveEcho"]` даёт Эхо своим существам в руке;
`doubleHeroPower` удваивает только урон/лечение силы (ауры складываются).
`HandCardView.Keywords` передаёт действующие ключевые слова руки её владельцу.
Ауры руки также входят в отображаемые чары и не изменяют печатное определение.

`afterCardPlayed` — событие после полного разрешения карты/смертей и записи в
историю хода. `playedThisTurn` допускает `player` (по умолчанию `friendly`);
на `cardPlayed` текущая карта ещё не записана, на `afterCardPlayed` уже записана.
Фильтр `keywords` для `cardPlayed` проверяет ключевые слова при начале розыгрыша,
включая временную ауру Эха, а не только печатное определение.
Условие `eventWasRightmost` использует снимок позиции до удаления карты из руки:
последующий добор, сброс или заполнение руки не меняют результат. Само по себе
разыгранное существо не отвечает на собственные `afterPlay` / `afterCardPlayed`;
для слушателей в игре сохраняется граница начала розыгрыша даже после смертей.
`afterPlay` использует одну очередь с соответствующими реакциями на тип карты:
порядок определяется доминирующим игроком и порядком появления слушателей.
Срабатывает и после отменённой карты, хотя `afterSpellCast` с 11.2 этого не делает.
На `afterPlay` текущая карта ещё не записана в историю розыгрышей; для счётчиков
с включением текущей карты используется позднее `afterCardPlayed`.

`cardShuffled` не вызывается начальной подготовкой колод, муллиганом или обычной
перестановкой колоды. Дополнительные копии Augmented Elekk записываются в журнал
как замешанные карты, но не порождают новый `cardShuffled`: несколько Элекков дают
по одной копии каждый без рекурсии.


## Дополнительные механики Бумного дня

- `attacksOnlyAfterSpell: true` запрещает обычную атаку до успешного применения
  заклинания владельцем за текущий ход; немота снимает ограничение.
- `isTreant: true` отмечает семейство Treant, не создавая новую расу. Фильтр
  `isTreant` и счётчик `per: "friendlyDeaths"` используют историю смертей.
- `copiesLastMinionPlayed: true` сохраняет в руке поведение Floop после смены
  определения. Снимок руки в начале последовательности не позволяет новой
  копии отвечать на действие, которое её создало.
- `discountsDeathrattlesWithDoom: true` сочетается с `costAuras` Reckless
  Experimenter; при розыгрыше существа с хрипом фиксируется отложенная смерть.
- `playerAuras` поддерживает `doubleHealing`, `doubleDeathrattles` и
  временное `spellLifesteal`. Удвоение хрипов не складывается, лечение складывается.
- `rotatingHeroPowers` содержит ID сил героя: начальная выбирается случайно,
  затем меняется в начале каждого своего хода без повторения предыдущей.
- `startingDeckPool` указывает на именованный исторический пул из `Data/Decks/`.
  Такая карта образует однокарточную колоду; герой и 30 карт выбираются до
  муллигана из полного проверенного пула нужного билда.
- Фильтр `notKeywords` исключает существо, у которого уже есть указанные
  ключевые слова (Autodefense Matrix).

Скрипты, создающие триггеры во время партии, используют `ScriptEffect.Runtime`
для связывания зарегистрированного скрипта без аргументов. Обычные эффекты
JSON по-прежнему связываются и проверяются при загрузке базы карт.

### Подсветка условного розыгрыша

Клиент использует `HandCardView.ConditionalEffectActive`: доступная карта с
выполненным условием эффекта подсвечивается оранжевым. Проверяются детерминированные
условия бонусных веток `if` верхнего уровня `effects`/`battlecry`, а также
условие включения цели `target.if`; условия, требующие выбранной
цели, и случайные условия не вычисляются для подсветки. Это не расходует RNG.
Для условного эффекта внутри C#-скрипта задайте `highlightIf` на определении карты
в том же синтаксисе условий. Это только представление: само поведение скрипта
не меняется. Для условий контроля учитывается разыгрываемое существо.

Обычная ветка альтернативы не считается активацией бонуса: для пары `if: X`
и `if: {not: X}` подсветка проверяет X, а не «любая ветка выполнима».
Это важно для Cold Blood, Eviscerate, Kill Command и Mortal Strike. Самостоятельное
отрицательное условие, как у Night Prowler, продолжает работать. `highlightIf`
имеет приоритет для эффектов с другой семантикой бонуса.

Для `holding` доступны `currentCost: true` (стоимость с текущими изменениями),
`startedInDeck: false` (карта не из стартовой колоды) и `notClasses: [...]`.
Эти свойства используются в явных условиях скриптовых боевых кличей; значения
по умолчанию сохраняют прежнее поведение `holding`. Условия чётности боевых
кличей проверяют оставшуюся колоду и печатные стоимости. Стартовые эффекты
Баку/Генна не являются бонусом при розыгрыше и не включают эту подсветку.

Регрессии `ConditionalPlayHighlightTests` используют настоящие определения карт
и `HandHighlightData.json` (16 строк из enUS 23966; исходный архив сверен по SHA-256
с манифестом года Ворона). Они проверяют серию приёмов до/после розыгрыша и
после смены хода, текущую чётность колоды, скидки, изменение руки/стола и
отдельные отрицательные условия. Случайные результаты после начала эффекта
(Raven Familiar, Roll the Bones) заранее не предсказываются.
