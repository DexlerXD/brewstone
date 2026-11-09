# Покрытие карт Ведьминого леса

Приоритет владельца после PR №38: сначала реализовать все 135 коллекционных карт
и необходимые токены, затем вступительные анимации Баку/Генна, затем общая приёмка.
Анимации остаются обязательными до объявления формата готовым. Три проверочные
колоды не заменяют полное покрытие сета.

Состояние на 2026-11-09, билд **23966**: отчёт помечает реализованными **108/135**
карт GILNEAS, весь Standard — **881/909**. `isInDevelopment` сохраняется.
Число отражает наличие поведения и данных, а не доказательство всех исторических
взаимодействий. Полнота случайных пулов пока ограничена реализованными картами.

## Первый карточный этап (PR №39)

Добавлены 43 определения через существующий язык эффектов:

- `GIL_118` — Deranged Doctor.
- `GIL_119` — Cauldron Elemental.
- `GIL_124` — Mossy Horror.
- `GIL_130` — Gloom Stag.
- `GIL_155` — Redband Wasp.
- `GIL_117` — Worgen Abomination.
- `GIL_190` — Nightscale Matriarch.
- `GIL_191` — Fiendish Circle.
- `GIL_212` — Ravencaller.
- `GIL_213` — Tanglefur Mystic.
- `GIL_513` — Lost Spirit.
- `GIL_526` — Wyrmguard.
- `GIL_601` — Scaleworm.
- `GIL_635` — Cathedral Gargoyle.
- `GIL_531` — Witch's Apprentice.
- `GIL_561` — Blackwald Pixie.
- `GIL_580` — Town Crier.
- `GIL_581` — Sandbinder.
- `GIL_608` — Witchwood Imp.
- `GIL_640` — Curio Collector.
- `GIL_645` — Bonfire Elemental.
- `GIL_648` — Chief Inspector.
- `GIL_650` — Houndmaster Shaw.
- `GIL_653` — Woodcutter's Axe.
- `GIL_655` — Festeroot Hulk.
- `GIL_596` — Silver Sword.
- `GIL_547` — Darius Crowley.
- `GIL_661` — Divine Hymn.
- `GIL_663` — Witchwood Apple.
- `GIL_667` — Rotten Applebaum.
- `GIL_677` — Face Collector.
- `GIL_682` — Muck Hunter.
- `GIL_683` — Marsh Drake.
- `GIL_693` — Blood Witch.
- `GIL_696` — Pick Pocket.
- `GIL_807` — Bogshaper.
- `GIL_816` — Swamp Dragon Egg.
- `GIL_827` — Blink Fox.
- `GIL_833` — Forest Guide.
- `GIL_835` — Squashling.
- `GIL_836` — Blazing Invocation.
- `GIL_837` — Glitter Moth.
- `GIL_902` — Cutthroat Buccaneer.

Используются импортированные токены `GIL_190t`, `GIL_191t`, `GIL_663t`,
`GIL_682t`, `GIL_683t`: характеристики/ключевые слова берутся из 23966.
Новые боевые кличи не исполняются при простом призыве.

Найдена и исправлена общая ошибка `DrawMatching`: добор по фильтру теперь запускает
`cardDrawn`, как обычный добор, после помещения карты в руку и Identify.
При отсутствии совпадения или сгорании карты событие не запускается.
Это нужно для сочетания Bogshaper/Town Crier/Sandbinder с Curio Collector.

Проверка: 38 новых тестовых случаев на малой офлайн-фикстуре печатных данных
из закреплённого enUS 23966, включая стороны эффектов, фильтры, ауры/немоту,
условия драконов/чётности/прошлого хода, настоящие атаки, смерть и добор.
Полный прогон: 573 теста движка и 19 сетевых. Сборка решения успешна.
60 партий BotFuzz с фокусом на эти 43 карты завершились без ошибок; все фокусные
карты были разыграны. Матрица трёх приёмочных колод: ещё 18 завершённых партий.
Графический клиент и TCP-матчи новых карт на реальных данных здесь не проверялись.

## Второй карточный этап

Добавлены ещё 26 коллекционных карт:

- `GIL_188` — Druid of the Scythe.
- `GIL_507` — Bewitched Guardian.
- `GIL_553` — Wispering Woods.
- `GIL_571` — Witching Hour.
- `GIL_637` — Ferocious Howl.
- `GIL_658` — Splintergraft.
- `GIL_518` — Wing Blast.
- `GIL_905` — Carrion Drake.
- `GIL_801` — Snap Freeze.
- `GIL_534` — Hench-Clan Thug.
- `GIL_578` — Countess Ashmore.
- `GIL_616` — Splitting Festeroot.
- `GIL_623` — Witchwood Grizzly.
- `GIL_624` — Night Prowler.
- `GIL_681` — Nightmare Amalgam.
- `GIL_815` — Baleful Banker.
- `GIL_819` — Witch's Cauldron.
- `GIL_134` — Holy Water.
- `GIL_156` — Quartz Elemental.
- `GIL_805` — Coffin Crasher.
- `GIL_687` — WANTED!.
- `GIL_508` — Duskbat.
- `GIL_543` — Dark Possession.
- `GIL_565` — Deathweb Spider.
- `GIL_152` — Blackhowl Gunspire.
- `GIL_685` — Paragon of Light.

Добавлены варианты выбора `GIL_188a`/`GIL_188b`, поведение `GIL_616t` и
использованы импортированные формы `GIL_188t`/`GIL_188t2`/`GIL_188t3`,
`GIL_616t2`, `GIL_508t`, `CS2_231`, `GAME_005`. Nightmare Amalgam использует
`race: all` из импортированных данных; существующие фильтры уже учитывают эту расу.

Новые общие возможности:

- `heroDamagedThisTurn`: факт урона герою, включая броню, исключая предотвращённый
  и нулевой урон. Флаг сбрасывается у обоих игроков при начале каждого хода,
  до стартовых эффектов и добора. Он не зависит от текущего недостающего здоровья.
- `minionDiedThisTurn`: использует существующий общий счётчик смертей; условие
  скидки Wing Blast пересчитывается и не переносится в следующий ход.
- `enemyCardsInHand`: множитель эффекта для Witchwood Grizzly.
- `shuffleIntoDeck` с `to`: замешивает напечатанную копию выбранного существа,
  без его текущих баффов; прежние режимы с id/источником сохранены.

29 новых тестовых случаев: условия и границы ходов, выбор обеих форм и Fandral,
смерти/токены/немота, добор по нескольким фильтрам, копии и точечные заклинания.
Полные тесты: **602 движка и 19 сетевых**, сборка решения успешна.
60 BotFuzz-партий с фокусом на эти 26 карт: все завершены, без ошибок, все карты
разыграны. Ещё 18 партий матрицы колод завершены. Это не визуальная/TCP-приёмка.

## Третий карточный этап

Добавлены ещё 13 карт:

- `GIL_128` — Emeriss.
- `GIL_198` — Azalina Soulthief.
- `GIL_840` — Lady in White.
- `GIL_125` — Mad Hatter.
- `GIL_583` — Totem Cruncher.
- `GIL_515` — Ratcatcher.
- `GIL_548` — Book of Specters.
- `GIL_537` — Deadly Arsenal.
- `GIL_584` — Witchwood Piper.
- `GIL_691` — Archmage Arugal.
- `GIL_620` — Dollmaster Dorian.
- `GIL_817` — The Glass Knight.
- `GIL_607` — Toxmonger.

Для уникальных эффектов используются именованные скрипты в `WitchwoodScripts.cs`;
числа печатных характеристик берутся из импорта 23966. Piper использует общий
добор с `lowestCost`: выбирает случайную карту среди минимальных подходящих,
учитывая индивидуальные изменения стоимости в колоде, без аур для карт в руке.

Копии Аругала/Азалины сохраняют скидки, баффы, дополнительные ключевые слова,
прогресс и хрипы, получают новые id и владельца; созданная копия не считается
картой исходной колоды. Все свойства установлены до события добавления в руку.
Дориан создаёт 1/1 до триггеров призыва, сохраняет ключевые слова/хрипы, не запускает
боевой клич и оставляет оригинал в руке. Полный стол/рука и сгорание обрабатываются.

Азалина заменяет руку без сброса. При такой замене `CardDestroyed.Reveal = false`
скрывает прежние карты от соперника, включая названия и промежуточные снимки
характеристик. Обычное уничтожение (Skulking Geist) сохраняет раскрытие по умолчанию.
Для нового поля добавлена проверка сериализации в сетевой протокол.

Book of Specters обрабатывает карты последовательно, сбрасывая взятые заклинания
перед следующим добором; сгоревшая карта не считается взятой. The Glass Knight
срабатывает по источнику настоящего лечения, даже если исцелён враг. Toxmonger
выдаёт яд в фазе On Play, до боевого клича, и не срабатывает на простой призыв.

Проверка: 30 новых случаев движка и два случая сериализации сетевого протокола;
полный прогон — **632 теста движка и 21 сетевой**. Решение собрано без ошибок.
60 BotFuzz-партий с фокусом на 13 карт и 18 партий матрицы колод завершены;
все фокусные карты были разыграны. Графическая/TCP-приёмка новых карт не проводилась.

## Оставшиеся 27 карт

Список получен из `report --list`, сопоставлен с enUS 23966. До анимаций остаются
превращения в руке, аура Эха, история боевых кличей/розыгрышей, сложные копии,
секреты, временные ограничения и герой Хагата.

### DRUID

- [ ] `GIL_800` — Duskfallen Aviana.

### HUNTER

- [ ] `GIL_200` — Duskhaven Hunter.
- [ ] `GIL_577` — Rat Trap.
- [ ] `GIL_828` — Dire Frenzy.

### MAGE

- [ ] `GIL_116` — Arcane Keysmith.
- [ ] `GIL_549` — Toki, Time-Tinker.

### NEUTRAL

- [ ] `GIL_201` — Pumpkin Peasant.
- [ ] `GIL_202` — Gilnean Royal Guard.
- [ ] `GIL_528` — Swift Messenger.
- [ ] `GIL_529` — Spellshifter.
- [ ] `GIL_614` — Voodoo Doll.
- [ ] `GIL_646` — Clockwork Automaton.

### PALADIN

- [ ] `GIL_203` — Rebuke.
- [ ] `GIL_634` — Bellringer Sentry.
- [ ] `GIL_694` — Prince Liam.
- [ ] `GIL_903` — Hidden Wisdom.

### PRIEST

- [ ] `GIL_142` — Chameleos.
- [ ] `GIL_813` — Vivid Nightmare.

### ROGUE

- [ ] `GIL_510` — Mistwraith.
- [ ] `GIL_557` — Cursed Castaway.
- [ ] `GIL_598` — Tess Greymane.
- [ ] `GIL_672` — Spectral Cutlass.

### SHAMAN

- [ ] `GIL_504` — Hagatha the Witch.
- [ ] `GIL_820` — Shudderwock.

### WARLOCK

- [ ] `GIL_618` — Glinda Crowskin.
- [ ] `GIL_665` — Curse of Weakness.
- [ ] `GIL_825` — Lord Godfrey.

Повторная проверка из корня репозитория после импорта данных:

```bash
dotnet run --project engine/BrewStone.Cli -- report --format standard-witchwood-release --data cards-cache/hsjson-23966-ruRU.json --list
```
