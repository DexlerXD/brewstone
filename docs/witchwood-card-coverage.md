# Покрытие карт Ведьминого леса

Приоритет владельца после PR №38: сначала реализовать все 135 коллекционных карт
и необходимые токены, затем вступительные анимации Баку/Генна, затем общая приёмка.
Анимации остаются обязательными до объявления формата готовым. Три проверочные
колоды не заменяют полное покрытие сета.

Состояние на 2026-11-09, билд **23966**: отчёт помечает реализованными **69/135**
карт GILNEAS, весь Standard — **842/909**. `isInDevelopment` сохраняется.
Число отражает наличие поведения и данных, а не доказательство всех исторических
взаимодействий. Полнота случайных пулов пока ограничена реализованными картами.

## Текущий карточный этап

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

## Оставшиеся 66 карт

Список получен из `report --list`, сопоставлен с enUS 23966.
Следующие PR должны закрывать этот список и необходимые зависимости, прежде чем
переходить к анимациям. В числе общих задач — превращения в руке, аура Эха,
история боевых кличей/розыгрышей, эффекты по факту гибели цели и героя Хагаты.

### DRUID

- [ ] `GIL_188` — Druid of the Scythe.
- [ ] `GIL_507` — Bewitched Guardian.
- [ ] `GIL_553` — Wispering Woods.
- [ ] `GIL_571` — Witching Hour.
- [ ] `GIL_637` — Ferocious Howl.
- [ ] `GIL_658` — Splintergraft.
- [ ] `GIL_800` — Duskfallen Aviana.

### HUNTER

- [ ] `GIL_128` — Emeriss.
- [ ] `GIL_200` — Duskhaven Hunter.
- [ ] `GIL_518` — Wing Blast.
- [ ] `GIL_577` — Rat Trap.
- [ ] `GIL_607` — Toxmonger.
- [ ] `GIL_828` — Dire Frenzy.
- [ ] `GIL_905` — Carrion Drake.

### MAGE

- [ ] `GIL_116` — Arcane Keysmith.
- [ ] `GIL_548` — Book of Specters.
- [ ] `GIL_549` — Toki, Time-Tinker.
- [ ] `GIL_691` — Archmage Arugal.
- [ ] `GIL_801` — Snap Freeze.

### NEUTRAL

- [ ] `GIL_125` — Mad Hatter.
- [ ] `GIL_198` — Azalina Soulthief.
- [ ] `GIL_201` — Pumpkin Peasant.
- [ ] `GIL_202` — Gilnean Royal Guard.
- [ ] `GIL_528` — Swift Messenger.
- [ ] `GIL_529` — Spellshifter.
- [ ] `GIL_534` — Hench-Clan Thug.
- [ ] `GIL_578` — Countess Ashmore.
- [ ] `GIL_584` — Witchwood Piper.
- [ ] `GIL_614` — Voodoo Doll.
- [ ] `GIL_616` — Splitting Festeroot.
- [ ] `GIL_620` — Dollmaster Dorian.
- [ ] `GIL_623` — Witchwood Grizzly.
- [ ] `GIL_624` — Night Prowler.
- [ ] `GIL_646` — Clockwork Automaton.
- [ ] `GIL_681` — Nightmare Amalgam.
- [ ] `GIL_815` — Baleful Banker.
- [ ] `GIL_819` — Witch's Cauldron.

### PALADIN

- [ ] `GIL_203` — Rebuke.
- [ ] `GIL_634` — Bellringer Sentry.
- [ ] `GIL_685` — Paragon of Light.
- [ ] `GIL_694` — Prince Liam.
- [ ] `GIL_817` — The Glass Knight.
- [ ] `GIL_903` — Hidden Wisdom.

### PRIEST

- [ ] `GIL_134` — Holy Water.
- [ ] `GIL_142` — Chameleos.
- [ ] `GIL_156` — Quartz Elemental.
- [ ] `GIL_805` — Coffin Crasher.
- [ ] `GIL_813` — Vivid Nightmare.
- [ ] `GIL_840` — Lady in White.

### ROGUE

- [ ] `GIL_510` — Mistwraith.
- [ ] `GIL_557` — Cursed Castaway.
- [ ] `GIL_598` — Tess Greymane.
- [ ] `GIL_672` — Spectral Cutlass.
- [ ] `GIL_687` — WANTED!.

### SHAMAN

- [ ] `GIL_504` — Hagatha the Witch.
- [ ] `GIL_583` — Totem Cruncher.
- [ ] `GIL_820` — Shudderwock.

### WARLOCK

- [ ] `GIL_508` — Duskbat.
- [ ] `GIL_515` — Ratcatcher.
- [ ] `GIL_543` — Dark Possession.
- [ ] `GIL_565` — Deathweb Spider.
- [ ] `GIL_618` — Glinda Crowskin.
- [ ] `GIL_665` — Curse of Weakness.
- [ ] `GIL_825` — Lord Godfrey.

### WARRIOR

- [ ] `GIL_152` — Blackhowl Gunspire.
- [ ] `GIL_537` — Deadly Arsenal.

Повторная проверка из корня репозитория после импорта данных:

```bash
dotnet run --project engine/BrewStone.Cli -- report --format standard-witchwood-release --data cards-cache/hsjson-23966-ruRU.json --list
```
