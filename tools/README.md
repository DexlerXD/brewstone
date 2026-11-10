# Инструменты разработки

Всё здесь — для проверки изменений: тесты без NuGet, прогон ботов на реальных картах,
скриншоты клиента без экрана. Нужен .NET 8 SDK; для клиента — Godot 4.7 .NET.

## Тесты без NuGet: `TestRunner/`

Обычный способ — `dotnet test engine/BrewStone.Engine.Tests` и `dotnet test server/BrewStone.Net.Tests`.
Там, где NuGet недоступен (песочница без интернета), xUnit не восстановить. Тогда те же тесты
запускаются консольным приложением с маленькой заменой xUnit (`TestRunner/Shim.cs`):

```bash
dotnet run --project tools/TestRunner/Engine          # все тесты движка
dotnet run --project tools/TestRunner/Engine -- Kc    # только классы, в имени которых есть "Kc"
dotnet run --project tools/TestRunner/Net             # сетевые тесты
```

Тесты с `[Fact(Skip = "...")]` пропускаются, как в xUnit. Так помечены тесты правил Hearthstone,
которым движок пока не следует (`RulesTests`, свод правил — `claude/rules.md` в документах проекта).
Прогнать и их: `dotnet run --project tools/TestRunner/Engine -- Rules --skipped` — их падения выводятся
как `EXPECTED FAIL`, а если такой тест начал проходить, раннер просит снять с него `Skip`.
Тесты с `[crash]` в причине не запускаются и с `--skipped`: они роняют весь процесс.

Проекты подхватывают все `*.cs` из папок тестов сами, ничего добавлять не нужно. Если тест
использует метод `Assert`, которого нет в `Shim.cs`, его надо дописать туда.

## Данные карт

Данные карт Hearthstone принадлежат Blizzard и в репозиторий не попадают. Импорт (один раз):

```bash
dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU
# -> cards-cache/hsjson-22611-ruRU.json
```

Если api.hearthstonejson.com недоступен, файлы `cards.json` можно скачать вручную и
сконвертировать: `import --file cards.ruRU.json --english cards.enUS.json --build 22611 --lang ruRU`
(подробнее в `docs/cards.md`).

Исторические исходники шести срезов года Ворона можно скачать и сверить с
сохранёнными SHA-256 без .NET и без импорта в движок:

```bash
python3 tools/verify_raven_snapshots.py --download
python3 tools/verify_raven_snapshots.py  # проверить кеш без сети
```

Нужен только Python 3. Исходники сохраняются в `cards-cache/raven-sources/`;
`--cache PATH` меняет каталог. Источники, границы срезов и ограничения проверки —
в [`docs/year-of-raven-formats.md`](../docs/year-of-raven-formats.md).

## Партии ботов: `BotFuzz/`

Играет много партий бот против бота случайными колодами на реальных картах и сообщает о падениях,
ошибках движка и зависших партиях. Самая быстрая проверка, что изменение движка ничего не сломало.

```bash
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-22611-ruRU.json 100
dotnet run --project tools/BotFuzz -- cards-cache/hsjson-23576-ruRU.json 100 --format standard-2018-03
dotnet run --project tools/BotFuzz -- <данные> 100 --format standard-2017-12 --focus ids.txt
```

Данные должны быть из билда формата (без `--format` — формата по умолчанию), иначе BotFuzz
сразу скажет, какой билд нужен.

`--focus` — файл с id карт (по одному в строке): колоды собираются в основном из них,
в конце выводятся те, что так и не были разыграны. Код возврата не 0, если что-то пошло не так.

`--from N` starts at game N, so `<games> = N + 1` replays a single game. A stuck game is printed
with its turn and last events.

## Проверочные колоды Ведьминого леса

```bash
dotnet run --project tools/WitchwoodDecks -- cards-cache/hsjson-23966-ruRU.json
dotnet run --project tools/WitchwoodDecks -- cards-cache/hsjson-23966-ruRU.json 2
```

Первая команда проверяет три 30-карточных списка, обязательные токены и коды колод.
Вторая дополнительно играет 18 партий: по две для каждой пары с учётом порядка и зеркал.
Описание, состав и ограничения — в [`docs/witchwood-decks.md`](../docs/witchwood-decks.md).
Текущий статус клиента и ограничения — в [инструкции запуска](../docs/witchwood-playing.md).
Эта утилита работает через GameSession, без графического клиента.

## TCP-матрица Ведьминого леса: `WitchwoodNetwork/`

```bash
dotnet run --project tools/WitchwoodNetwork -- cards-cache/hsjson-23966-ruRU.json
```

Играет до конца девять упорядоченных пар трёх готовых колод, включая зеркала.
Каждая партия использует MatchServer на свободном loopback-порту и два MatchClient:
лобби, готовность, муллиганы, выборы и команды проходят по настоящему TCP.
Читы выключены. Проверяются скрытая рука соперника, отсутствие раннего показа силы,
число вступительных событий и названия их источников. При сбое/тайм-ауте код возврата
не 0. Godot и соединение через интернет эта утилита не проверяет.

## Клиент без экрана: `shot.sh` и DevDriver

Клиент понимает аргументы после `--` (`client/src/Dev/DevDriver.cs`). С `xvfb-run` его можно
запустить без монитора, нажать что нужно и сохранить скриншоты:

```bash
GODOT=/path/to/godot-mono tools/shot.sh -- \
  --quickstart --mode hotseat --data "$PWD/cards-cache/hsjson-22611-ruRU.json" \
  --p1 mage --p2 warlock --seed 3 --no-art \
  --click "8:960,700" --shots "6;12" --shot-prefix /tmp/shot --quit-after 13
```

| Аргумент | Что делает |
|---|---|
| `--quickstart` | сразу начать матч с настройками меню |
| `--data FILE` | файл данных карт |
| `--p1 KEY`, `--p2 KEY` | колоды: `mage`, `warlock`, `warrior` или код колоды |
| `--format ID` | формат партии, например `standard-witchwood-release` |
| `--animations normal\|fast\|off` | начальная скорость анимаций |
| `--mode bot\|hotseat\|bots` | `bots` — играют два бота |
| `--seed N` | сид партии |
| `--click "T:X,Y;…"` | клик в секунду T по точке окна X,Y (`rT:X,Y` — правой кнопкой) |
| `--move "T:X,Y;…"` | передвинуть мышь (наведение, стрелка прицеливания) |
| `--drag "T:X,Y>X,Y;…"` | нажать, протянуть за полсекунды, отпустить |
| `--type "T:текст;…"` | ввести текст в поле с фокусом |
| `--shots "T;T;…"` | скриншоты, сохраняются как `PREFIX-01.png`, `PREFIX-02.png`, … |
| `--shot-prefix PATH` | куда сохранять скриншоты |
| `--quit-after T` | выйти через T секунд |
| `--no-art`, `--no-art-download` | без артов карт / не скачивать недостающие |
| `--cheats`, `--open-decks` | в лобби: разрешить читы, открытые колоды |

Сетевая игра двух клиентов на одной машине (для проверки протокола):

```bash
tools/shot.sh -- --net host --port 7790 --name A --deck mage --auto-ready --data … --shots … --shot-prefix /tmp/host --quit-after 40 &
tools/shot.sh -- --net join --address 127.0.0.1:7790 --name B --deck warlock --auto-ready --data … --shots … --shot-prefix /tmp/join --quit-after 40
```

Под Xvfb кадров в секунду мало, анимации на скриншотах выглядят застывшими — это не баг.

## Прочее

- `publish-server.sh` / `publish-server.bat` — сборка сервера для VPS.
- `make_deckcode_remap.py` — таблица соответствия id карт для кодов колод.
