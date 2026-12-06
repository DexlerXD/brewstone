# Бумный день: второй карточный этап

Здесь сохранены результаты этапа `fb96c39`. Текущее покрытие и следующие этапы —
в [общем отчёте](boomsday-card-coverage.md).

На 2026-11-23 добавлены ещё **26 коллекционных карт**, две карты выбора Tending
Tauren и Radioactive Ooze. Покрытие обоих срезов выросло с **61 до 87/135**,
Standard — с **969 до 995/1044**. `isInDevelopment: true` сохраняется.

Поведение — `Data/Cards/hearthstone/boomsday-advanced.json`, специальные эффекты —
`Cards/Effects/BoomsdayScripts.cs`. Скрипты подключены в реестр только после
замены старых незарегистрированных заглушек проверенными реализациями;
Seaforium Bomber и Zerek этим этапом не включены.

Статы и тексты берутся из билдов 25770 и 27358. Поля обеих офлайн-фикстур
(теперь по **97 записей**) сверены с соответствующими исходниками; четыре
исходника enUS/ruRU повторно проверены по SHA-256 из
[манифеста](year-of-raven-hsjson.json).

## Карты

| ID | Карта | Класс |
| --- | --- | --- |
| `BOT_404` | Juicy Psychmelon | DRUID |
| `BOT_422` | Tending Tauren | DRUID |
| `BOT_438` | Cybertech Chip | HUNTER |
| `BOT_256` | Astromancer | MAGE |
| `BOT_453` | Shooting Star | MAGE |
| `BOT_601` | Meteorologist | MAGE |
| `BOT_267` | Piloted Reaper | NEUTRAL |
| `BOT_413` | Brainstormer | NEUTRAL |
| `BOT_424` | Mecha'thun | NEUTRAL |
| `BOT_544` | Loose Specimen | NEUTRAL |
| `BOT_550` | Electrowright | NEUTRAL |
| `BOT_552` | Star Aligner | NEUTRAL |
| `BOT_606` | Kaboom Bot | NEUTRAL |
| `BOT_907` | Galvanizer | NEUTRAL |
| `BOT_909` | Crystology | PALADIN |
| `BOT_517` | Topsy Turvy | PRIEST |
| `BOT_084` | Violet Haze | ROGUE |
| `BOT_242` | Myra's Unstable Element | ROGUE |
| `BOT_283` | Pogo-Hopper | ROGUE |
| `BOT_565` | Blightnozzle Crawler | ROGUE |
| `BOT_576` | Crazed Chemist | ROGUE |
| `BOT_099` | Eureka! | SHAMAN |
| `BOT_245` | The Storm Bringer | SHAMAN |
| `BOT_407` | Thunderhead | SHAMAN |
| `BOT_263` | Soul Infusion | WARLOCK |
| `BOT_521` | Ectomancy | WARLOCK |

## Проверенные детали

- Pogo-Hopper считает предыдущие розыгрыши за матч, включая прошлые ходы;
  карты в руке, колоде и призванные копии не увеличивают счётчик. В 2018 году
  его стоимость — 2, а не более поздняя 1.
- Myra's Unstable Element продолжает опустошать колоду при полной руке,
  сжигая лишние карты. Само отсутствие карт в колоде не вызывает дополнительный добор.
- Crystology выбирает существ с текущей атакой 1, учитывая усиления/ослабления
  в колоде. Juicy Psychmelon учитывает индивидуальные изменения стоимости и
  добирает последовательно 7, 8, 9, 10. Обе карты используют общий путь добора
  конкретной карты, сохраняя реакции на добор и ограничения руки.
- Electrowright и Piloted Reaper учитывают текущую стоимость карты в руке.
  Eureka сохраняет оригинал в руке и переносит чары в призванную копию.
- Thunderhead призывает искры после разрешения карты с перегрузкой; искры
  не получают урон от только что разыгранной Beakered Lightning.
- Tending Tauren поддерживает оба варианта и Choose Both: сначала усиление
  других существ, затем призыв двух древней без этого усиления.
- Mecha'thun требует одновременно пустые руку, колоду и стол после своей смерти.
- Meteorologist считает оставшуюся руку и не получает бонус от Spell Damage.
  Превращения Storm Bringer не вызывают хрипы заменённых существ.

Полный прогон: **924 теста движка**, **26 сетевых**, без ошибок. Добавлены
**68 новых случаев**; предыдущие 97 карточных случаев также прошли.
Сборка `BrewStone.sln`, включая Godot C#-клиент, успешна; остаются три прежних
предупреждения xUnit1031 в сетевых тестах.

По **36 партий BotFuzz** на каждый срез (seed 0–35), фокус —
`boomsday-advanced-focus.txt`: **72/72 завершились**, без зависаний, падений
и ошибок движка. Все 26 карт были разыграны хотя бы раз в каждом срезе;
это не полная проверка всех взаимодействий.

```bash
dotnet test engine/BrewStone.Engine.Tests
dotnet test server/BrewStone.Net.Tests
dotnet build BrewStone.sln
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-25770-ruRU.json 36 --format standard-boomsday-release --focus docs/boomsday-advanced-focus.txt
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-27358-ruRU.json 36 --format standard-boomsday-final --focus docs/boomsday-advanced-focus.txt
```

Остаётся **48 карт**. Ограничения случайных пулов, исторические допущения
и незавершённая клиентская приёмка из
[общего отчёта покрытия](boomsday-card-coverage.md) сохраняются.
