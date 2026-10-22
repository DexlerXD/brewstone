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
`standard2017-neutral.json`. Карты без собственного поведения («ванильные»: только статы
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
| `keywords` | существа, оружие, заклинания | список: `taunt`, `charge`, `divineShield`, `windfury`, `stealth`, `poisonous`, `lifesteal`, `freeze`, `cantAttack`, `elusive` (нельзя выбрать целью заклинаний и сил героя) |
| `spellDamage` | существа | +N к урону заклинаний |
| `text` | все | текст для показа игроку, на правила не влияет |
| `collectible` | все | `false` для токенов, сил героя, героев |
| `target` | заклинания, силы героя, боевые кличи | кого выбирает игрок: `anyCharacter`, `anyMinion`, `enemyCharacter`, `enemyMinion`, `friendlyCharacter`, `friendlyMinion`. С фильтром: `{ "type": "anyMinion", "where": { "race": "murloc" } }` |
| `effects` | заклинания, силы героя | список действий |
| `battlecry` | существа, оружие | список действий при розыгрыше из руки |
| `deathrattle` | существа, оружие | список действий при смерти |
| `triggers` | существа, оружие | см. ниже |
| `auras` | существа | см. ниже |
| `heroPower` | герои | id силы героя |
| `handTriggers` | карты в руке | триггеры, которые работают, пока карта в руке (камни-заклинания) |
| `onDiscard` | существа, заклинания, оружие | список действий, когда карту сбрасывают из руки (Silverware Golem) |
| `costModifiers` | карты в руке | изменение своей стоимости, см. «Стоимость» |
| `costAuras` | существа | изменение стоимости карт в руке, пока существо на столе |

Если у карты есть `target`, хотя бы одно действие должно использовать `"to": "target"`,
и наоборот: загрузчик проверит. Боевой клич без доступных целей просто не срабатывает,
а заклинание без целей нельзя разыграть.

## Действия

Каждое действие — объект с полем `do`. Любому действию можно добавить условие `"if"`.

| `do` | Поля | Пример |
|---|---|---|
| `damage` | `amount`, `to` | `{ "do": "damage", "amount": 6, "to": "target" }` |
| `damage` | `amountFrom`, `to` | урон, равный атаке: `targetAttack` — выбранной цели (Shadowflame), `selfAttack` — источника (Sergeant Sally). Урон заклинаний не добавляется |
| `splitDamage` | `amount`, `among` | Arcane Missiles: `{ "do": "splitDamage", "amount": 3, "among": "enemyCharacters" }` |
| `heal` | `amount`, `to` | |
| `destroy` | `to` | |
| `buff` | `attack`, `health`, `to`, `thisTurn` | `thisTurn: true` — атака только до конца хода |
| `giveKeywords` | `keywords`, `to` | `{ "do": "giveKeywords", "keywords": ["taunt"], "to": "target" }` |
| `freeze` | `to` | |
| `silence` | `to` | |
| `draw` | `count`, `player`, `where` | с `where` — случайная подходящая карта из колоды («возьмите мурлока») |
| `discard` | `count`, `player` | случайные карты |
| `gainMana` | `amount`, `player` | мана только на этот ход |
| `gainManaCrystals` | `amount`, `empty`, `player` | кристаллы маны; `empty: true` — пустые (Wild Growth) |
| `gainArmor` | `amount`, `player` | |
| `summon` | `card`, `count`, `player` | клич ставит справа от существа, предсмертный хрип — на его место |
| `summonRandom` | `where`, `count`, `player` | случайное коллекционное существо по фильтру |
| `summonCopy` | `to`, `count` | точная копия (статы, баффы, урон) рядом с оригиналом |
| `recruit` | `where`, `count` | вербовка: случайное подходящее существо из колоды на стол |
| `addToHand` | `card`, `count`, `player` | |
| `addRandomToHand` | `where`, `count`, `player` | случайная коллекционная карта по фильтру |
| `copyToHand` | `to`, `player` | копия карты существа в руку |
| `shuffleIntoDeck` | `card`, `count`, `player` | без `card` — сама карта-источник |
| `transform` | `card`, `to` | превращение (Polymorph, Hex) |
| `returnToHand` | `to` | вернуть существо в руку владельца |
| `destroy` | `to`, `remember` | с `remember: true` существо запоминает, кого уничтожило |
| `summonRemembered` | `count` | призвать запомненных (Carnivorous Cube) |
| `equipWeapon` | `card` | |
| `destroyWeapon` | `player` | по умолчанию оружие противника |
| `buffWeapon` | `attack`, `durability`, `player` | прочность может уменьшаться (Bloodsail Corsair) |
| `summonFromHand` | `where`, `count`, `player` | случайное подходящее существо из руки на стол (Skull of the Man'ari; `player: enemy` — Dirty Rat) |
| `resurrect` | `from`, `where`, `random` | призвать погибших (`from: died`) или сброшенных (`from: discarded`) в этом матче существ игрока. Без `random` — всех по порядку (Bloodreaver Gul'dan), с `random: 1` — одно случайное (Cruel Dinomancer) |
| `summonThis` | — | призвать саму карту-источник (для `onDiscard`) |
| `changeControl` | `to`, `player` | забрать существ себе (Mind Control); `player: enemy` — отдать противнику (Treachery). Если стол полон, существо уничтожается |
| `destroyAtTurnStart` | `to` | уничтожить в начале вашего следующего хода (Corruption); немота снимает |
| `destroyManaCrystals` | `amount`, `player` | уничтожить кристаллы маны (Felguard) |
| `mill` | `count`, `player` | уничтожить верхние карты колоды; по умолчанию противника (Gnomeferatu) |
| `transformInHand` | `card` | карта в руке превращается в другую (улучшение камня-заклинания) |
| `becomeCopy` | `of` | существо-источник становится точной копией (Faceless Manipulator) |
| `triggerDeathrattle` | `to` | вызвать предсмертный хрип без смерти (Spiritsinger Umbra) |
| `replaceHero` | `card` | заменить героя картой героя: её здоровье и сила героя (Lord Jaraxxus). Существо-источник уходит со стола без смерти |
| `script` | `name` | код на C# для уникальных карт, см. `CardScripts`. Встроенные: `totemicCall`, `defile`, `forbiddenRitual`, `voidTerror`, `doom` |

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
`otherFriendlyMinions`, `adjacent`, `randomEnemyMinion`, `randomEnemyCharacter`,
`randomFriendlyMinion`, `randomOtherFriendlyMinion`.

**`player`** — `friendly` (по умолчанию), `enemy`, `both`.

Вместо строки можно указать объект с фильтром и случайным выбором:

```json
"to": { "from": "enemyMinions", "where": { "maxAttack": 2 }, "random": 1 }
```

### Фильтры (`where`)

Фильтр работает и для существ на столе, и для карт (в руке, колоде, случайном
пуле). Все указанные поля должны совпасть:
`race`, `notRace`, `type`, `class`, `rarity`, `cost`, `minCost`, `maxCost`,
`attack`, `minAttack`, `maxAttack`, `minHealth`, `keywords` (все из списка),
`damaged`, `hasDeathrattle`.

### Условия (`if`)

Строкой: `targetDied`, `hasWeapon`, `enemyHasWeapon`, `isMyTurn`, `isEnemyTurn`,
`damaged` (источник повреждён — для Исступления), `noDuplicatesInDeck` (в колоде
нет повторяющихся карт — Krul, Kazakus).

Объектом с одним ключом:

| Условие | Смысл |
|---|---|
| `{ "holding": { "race": "dragon" } }` | в руке есть подходящая карта |
| `{ "control": { "min": 2, "other": true } }` | под вашим контролем не меньше N подходящих существ (`other` — не считая себя); остальные поля — фильтр |
| `{ "enemyControls": { "keywords": ["taunt"] } }` | то же у противника |
| `{ "playedLastTurn": { "race": "elemental" } }` | на прошлом ходу вы разыграли подходящую карту |
| `{ "handSize": { "max": 0 } }`, `{ "enemyHandSize": { "min": 6 } }` | размер руки |
| `{ "target": { "race": "beast" } }` | выбранная цель подходит («если это зверь...»); `"friendly": true/false` — и она ваша/чужая (Demonfire) |
| `{ "heroHealth": { "max": 15 } }` | здоровье вашего героя в пределах (`min`, `max`, `player`) — Hooked Reaver |
| `{ "discardedThisGame": { "min": 3 } }` | вы сбросили не меньше N подходящих карт за матч |
| `{ "not": ... }` | отрицание любого условия |

## Триггеры

```json
"triggers": [
  { "on": "damageTaken", "scope": "self", "effects": [ { "do": "draw" } ] }
]
```

`on`: `turnStart`, `turnEnd`, `minionSummoned`, `minionDied`,
`spellCast` (до розыгрыша заклинания, как Mana Wyrm), `afterSpellCast`,
`cardPlayed` (любая карта из руки, до её эффекта), `damageTaken`, `healed`,
`attack` (до боя), `afterAttack`, `discarded` (карту сбросили из руки; Malchezaar's Imp).

`where` — фильтр того, с кем случилось событие: Murloc Tidecaller слушает
`"on": "minionSummoned", "scope": "otherFriendlyMinion", "where": { "race": "murloc" }`.

`scope` — чьи события слушать (по умолчанию `friendly`): `self`, `friendly`,
`otherFriendly`, `enemy`, `any`, `otherAny`, а также варианты только для
существ: `friendlyMinion`, `otherFriendlyMinion`, `enemyMinion`, `anyMinion`; и
`friendlyHero` — только ваш герой.

`by` — чьё было то, что вызвало событие (для `damageTaken` — источник урона):
`friendly` или `enemy`. «Урон от ваших же карт» у камня-заклинания:

```json
"handTriggers": [ { "on": "damageTaken", "scope": "friendlyHero", "by": "friendly",
                    "effects": [ { "do": "transformInHand", "card": "LOOT_043t2" } ] } ]
```
Для `turnStart`/`turnEnd` `friendly` означает «в начале/конце вашего хода».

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

Аура действует, пока существо на столе и не под немотой. Случайные селекторы
и `target` в аурах нельзя. Когда аура со здоровьем пропадает, текущее здоровье
сохраняется, если помещается в новый максимум.

## Стоимость

Цена на карте (`cost`) не меняется; сколько карта стоит сейчас, считает
`Game.GetCost`: сначала её собственные `costModifiers`, потом `costAuras`
существ на столе (по порядку розыгрыша). Стоимость не бывает меньше 0.

```json
"costModifiers": [ { "amount": -1, "per": "otherCardsInHand" } ]                // Mountain Giant
"costModifiers": [ { "amount": -2, "if": { "enemyControls": { "min": 3 } } } ]   // Second-Rate Bruiser
"costModifiers": [ { "setTo": 0, "if": "hasWeapon" } ]                           // «стоит (0), если...»
```

`per` (за каждый): `otherCardsInHand`, `minions` (все на столе), `heroDamage`
(урон вашего героя), `spellsCastThisGame`, `weaponAttack`, `enemyMinions`.
Без `per` изменение применяется один раз.

```json
"costAuras": [ { "amount": -2, "where": { "type": "minion" }, "minimum": 1 } ]   // Summoning Portal
"costAuras": [ { "amount": 1, "where": { "type": "minion" }, "player": "both" } ] // Mana Wraith
```

`player` — чьи карты: `friendly` (по умолчанию), `enemy`, `both`. `minimum` —
скидка не опускает цену ниже этого (если карта и так дешевле, цена не меняется).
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
Билд `22611` — патч 10.0, выход Кобольдов и Катакомб (декабрь 2017).

```bash
dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU
# -> cards-cache/hsjson-22611-ruRU.json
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
зато есть поле `"vanilla": true`.

### Отчёт о готовности

```bash
dotnet run --project engine/BrewStone.Cli -- report --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12 --list
```

Показывает, сколько карт формата уже реализовано, по наборам, и список карт,
которым ещё нужно поведение.

## Форматы и колоды

Встроенные форматы — в `engine/BrewStone.Engine/Data/Formats/`:
`standard-2017-12` (стандарт на момент выхода Кобольдов, без Зала славы)
и `wild-2017-12`. Формат задаёт билд для импорта, разрешённые наборы и запреты.

Правила колоды (`DeckRules.Validate`): 30 карт, не больше 2 копий
(легендарных — 1), карты своего класса или нейтральные, разрешённые форматом,
реализованные.

Коды колод Hearthstone (`DeckCode`) работают через `dbfId`, поэтому для них
нужны импортированные данные. Можно вставить как сам код, так и весь текст
колоды из игры или гайда, со строками `### ...` и `# ...`:

```bash
dotnet run --project engine/BrewStone.Cli -- play --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12 --p1 <код колоды>
```
