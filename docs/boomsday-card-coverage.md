# Бумный день: покрытие карт

Состояние на 2026-11-25: **135/135 коллекционных карт BOOMSDAY** в каждом из
двух срезов, **1043/1044 Standard**. Первый карточный этап поднял покрытие
с 14 до 61/135 (+47 карт и восемь токенов). Второй этап добавил ещё 26 карт,
подняв покрытие до 87/135. [Карты и проверки второго этапа](boomsday-advanced-cards.md).
Магнитный этап добавил семь карт: 94/135; [реализация и проверки](boomsday-magnetic-cards.md).
Этап руки и колоды добавил ещё семь: 101/135; [карты, источники и проверки](boomsday-hand-deck-cards.md).
Завершающий карточный этап добавил оставшиеся 34: **135/135**; [механики, рецепты, источники и проверки](boomsday-completion.md).
Оба формата открыты в обычном меню клиента и сервера.
[Как играть и результаты приёмки](boomsday-playing.md).

## Источники и исторические границы

Определения поведения находятся в `Data/Cards/hearthstone/boomsday*.json`.
Характеристики, ключевые слова, локализованные тексты и классы карт приходят из
HearthstoneJSON выбранного билда. Источники и SHA-256 зафиксированы в
[манифесте](year-of-raven-hsjson.json); четыре исходника `25770`/`27358`,
`enUS`/`ruRU` повторно сверены с манифестом.

Офлайн-фикстуры `BoomsdayBatch25770.json` и `BoomsdayBatch27358.json` содержат
по 765 записей с необходимыми полями из соответствующих английских архивов:
карты набора, 18 рецептов Whizbang и зависимости поведения.
Каждое сохранённое поле сверено с исходником. Полные дампы в Git не добавляются.

Существенные исторические детали:

- Giggling Inventor стоит 5 в релизном билде и 7 в октябрьском; стоимость берётся
  из данных, отдельная версия эффекта не нужна.
- Extra Arms и More Arms! в обоих срезах стоят 3. Первый эффект добавляет только
  More Arms!, а второй больше не создаёт карт.
- Microbot — `BOT_312t`, Jo-E Bot — `BOT_445t`, Robosaur — `BOT_537t`,
  Guard Bot — `BOT_218t`, Annoy-o-Tron — `BOT_270t`, Mechanical Dragon — `BOT_066t`,
  Spark — `BOT_102t`. `GVG_111t` — V-07-TR-0N, он не используется как микробот.
- Spirit Bomb наносит урон выбранному существу и своему герою одним шагом,
  до разрешения реакций на урон. Для этого добавлен общий селектор
  `targetAndFriendlyHero`; старые селекторы и их числовые значения сохраняются.
- Омега-карты проверяют общее число кристаллов, включая потраченные.
- Файлы `Data/CardDrafts/` остаются неактивными черновиками. В них есть неверные
  ID и описания; они не являются источником реализованного поведения.

## Первый карточный этап: 47 карт

| ID | Карта | Класс |
| --- | --- | --- |
| `BOT_054` | Biology Project | DRUID |
| `BOT_420` | Landscaping | DRUID |
| `BOT_033` | Bomb Toss | HUNTER |
| `BOT_034` | Boommaster Flark | HUNTER |
| `BOT_038` | Fireworks Tech | HUNTER |
| `BOT_251` | Spider Bomb | HUNTER |
| `BOT_402` | Secret Plan | HUNTER |
| `BOT_101` | Astral Rift | MAGE |
| `BOT_600` | Research Project | MAGE |
| `BOT_031` | Goblin Bomb | NEUTRAL |
| `BOT_066` | Mechanical Whelp | NEUTRAL |
| `BOT_079` | Faithful Lumi | NEUTRAL |
| `BOT_083` | Toxicologist | NEUTRAL |
| `BOT_102` | Spark Drill | NEUTRAL |
| `BOT_270` | Giggling Inventor | NEUTRAL |
| `BOT_296` | Omega Defender | NEUTRAL |
| `BOT_308` | Spring Rocket | NEUTRAL |
| `BOT_312` | Replicating Menace | NEUTRAL |
| `BOT_401` | Weaponized Piñata | NEUTRAL |
| `BOT_431` | Whirliglider | NEUTRAL |
| `BOT_445` | Mecharoo | NEUTRAL |
| `BOT_447` | Crystallizer | NEUTRAL |
| `BOT_448` | Damaged Stegotron | NEUTRAL |
| `BOT_532` | Explodinator | NEUTRAL |
| `BOT_535` | Microtech Controller | NEUTRAL |
| `BOT_538` | Spark Engine | NEUTRAL |
| `BOT_539` | Arcane Dynamo | NEUTRAL |
| `BOT_540` | E.M.P. Operative | NEUTRAL |
| `BOT_234` | Shrink Ray | PALADIN |
| `BOT_537` | Mechano-Egg | PALADIN |
| `BOT_910` | Glowstone Technician | PALADIN |
| `BOT_216` | Omega Medic | PRIEST |
| `BOT_219` | Extra Arms | PRIEST |
| `BOT_509` | Dead Ringer | PRIEST |
| `BOT_288` | Lab Recruiter | ROGUE |
| `BOT_508` | Necrium Vial | ROGUE |
| `BOT_246` | Beakered Lightning | SHAMAN |
| `BOT_291` | Storm Chaser | SHAMAN |
| `BOT_451` | Voltaic Burst | SHAMAN |
| `BOT_533` | Menacing Nimbus | SHAMAN |
| `BOT_222` | Spirit Bomb | WARLOCK |
| `BOT_224` | Doubling Imp | WARLOCK |
| `BOT_443` | Void Analyst | WARLOCK |
| `BOT_536` | Omega Agent | WARLOCK |
| `BOT_059` | Eternium Rover | WARRIOR |
| `BOT_067` | Rocket Boots | WARRIOR |
| `BOT_218` | Security Rover | WARRIOR |

## Проверка первого карточного этапа

- **856 тестов движка**, **26 сетевых тестов**, без ошибок. Новые 97 случаев
  проверяют импорт двух срезов, зависимости токенов, ограничения целей,
  магнитные хрипы, заполнение стола, урон и его реакции, усиленные копии,
  фильтрованный добор, генерацию, обе стороны проектов и омега-условия.
- `dotnet build BrewStone.sln` успешен, включая Godot C#-клиент. Остались три
  прежних предупреждения xUnit1031 в сетевых тестах; новых предупреждений нет.
- По **36 партий BotFuzz** на срез, seed 0–35, фокус — `boomsday-card-focus.txt`.
  Все **72/72** завершились без зависаний, падений и ошибок движка. Все 47 карт
  фокуса были разыграны хотя бы раз в каждом срезе. Это не доказывает полноту
  всех их взаимодействий.
- Отчёты по полным ruRU-импортам дают **61/135 BOOMSDAY**, **969/1044 Standard**
  в обоих срезах. Карты Бумного дня не допускаются в прежние Standard-форматы;
  полный регрессионный прогон прежних правил также успешен.

```bash
dotnet test engine/BrewStone.Engine.Tests
dotnet test server/BrewStone.Net.Tests
dotnet build BrewStone.sln
dotnet run --project engine/BrewStone.Cli -- report --format standard-boomsday-release --data cards-cache/hsjson-25770-ruRU.json --list
dotnet run --project engine/BrewStone.Cli -- report --format standard-boomsday-final --data cards-cache/hsjson-27358-ruRU.json --list
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-25770-ruRU.json 36 --format standard-boomsday-release --focus docs/boomsday-card-focus.txt
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-27358-ruRU.json 36 --format standard-boomsday-final --focus docs/boomsday-card-focus.txt
```

## Сохраняющиеся ограничения

У всех **135 карт набора** есть реализация. Для всего Standard остаётся
**Nozdormu** (1043/1044): нужен таймер хода. Он исключён из случайных пулов;
остальные коллекционные карты Standard доступны.

Оба среза открыты после приёмки 2026-11-24–25: 1164 теста движка, 28 сетевых,
сборка решения, 36 полных локальных партий и 18 полных TCP-матчей. Предыдущий
карточный этап дополнительно проверил 216 партий BotFuzz.
[Запуск, клиентская приёмка и повторение проверок](boomsday-playing.md).

Исторические вопросы сохраняются: ранние стадии Magnetic с Reckless Experimenter,
ошибки Elekk, отдельные случаи Floop/Florist, порядок и цели Boom-Zooka,
распределение зачарованных экземпляров Cloning Device. Общий классовый Discover
получил вес ×4, а выбор из конкретной колоды остался равномерным. Покрытие
135/135 не объявляет проверенными все редкие взаимодействия.
[Подробные источники и допущения](boomsday-completion.md),
[общие ограничения правил](boomsday-mechanics.md).
