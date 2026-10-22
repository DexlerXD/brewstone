# BrewStone

Клон Hearthstone с собственными картами. Главная цель — воссоздать
кардпул и мету старых стандартов (например, Kobolds & Catacombs, конец 2017)
и снова сыграть те матчи с друзьями.

## Структура

```
engine/
  BrewStone.Engine/        движок правил: чистый C#, без Godot
  BrewStone.Engine.Tests/  тесты движка (xUnit)
  BrewStone.Cli/           текстовый клиент для игры и отладки без Godot
client/                    Godot-проект: отрисовка, ввод, анимации
server/                    (планируется) сервер партий: .NET без Godot
```

Движок ничего не знает о Godot. Он хранит состояние партии, принимает
действия игроков (`PlayCard`, `Attack`, `UseHeroPower`, `EndTurn`) и сообщает
обо всём, что произошло, через события (`Game.Log`, `Game.EventRaised`).

Схема как в SS14: `engine` — общие правила, `server` считает партию,
`client` отправляет только намерения игрока и анимирует полученные события.
Кнопка «Host» в клиенте будет запускать локальный сервер.

## Запуск

Нужен .NET 8 SDK.

```bash
dotnet test engine/BrewStone.Engine.Tests        # тесты
dotnet run --project engine/BrewStone.Cli        # партия Маг vs Чернокнижник в терминале
dotnet run --project engine/BrewStone.Cli -- --seed 42   # повторить конкретную партию
dotnet run --project engine/BrewStone.Cli -- --p1 warrior --p2 mage --cards my-cards
```

Колоды для CLI: `mage`, `warlock`, `warrior` или код колоды Hearthstone.
`--cards` подгружает свои карты из папки, `--data` — импортированные данные.

Карты Hearthstone нужного билда (например, Кобольды и Катакомбы):

```bash
dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU
dotnet run --project engine/BrewStone.Cli -- report --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12
```

Godot-проект открывается из папки `client/` (Godot 4.7 .NET, пакет `godot-mono`).

## Карты

Карты описываются в JSON: встроенные наборы лежат в
`engine/BrewStone.Engine/Data/Cards/`, свои можно грузить из любой папки.
Данные карт настоящего Hearthstone (названия, статы, тексты) импортируются
из HearthstoneJSON для конкретного билда игры, а поведение берётся из наших файлов.
Всё описано в [docs/cards.md](docs/cards.md).

## Что уже есть в движке

- Ход, мана (до 10), добор, усталость, сжигание карт при полной руке, The Coin
- Стол до 7 существ, позиция при розыгрыше, болезнь призыва, бой, фаза смертей, победа и ничья
- Ключевые слова: Taunt, Charge, Divine Shield, Windfury, Stealth, Poisonous, Lifesteal, Freeze
- Заморозка, немота, баффы (в том числе «до конца хода»), лечение, броня, уничтожение
- Предсмертные хрипы, триггеры (начало/конец хода, призыв, смерть, заклинание, урон), ауры, Spell Damage
- Очередь триггеров как в Hearthstone и защита от бесконечных цепочек
- Оружие и атака героем, все 9 базовых сил героя, все 9 героев
- Карты в JSON с проверкой и понятными ошибками; C#-скрипты для уникальных карт
- Импорт карт из HearthstoneJSON для любого билда и языка, отчёт о готовности формата
- Форматы (стандарт и вольный, декабрь 2017), правила колоды, коды колод Hearthstone
- Детерминированный RNG: одинаковый seed даёт одинаковую партию
- 73 карты: все герои и силы героя, токены, часть Basic и Classic

## Дальше

- Муллиган
- Механики эпохи K&C: секреты, Discover, Choose One, Combo, Overload, Jade Golem,
  Adapt, квесты, Recruit, рыцари смерти, карты-заклинания-камни
- Мета-колоды K&C, начиная с куболока
- Подключение движка к Godot-клиенту и сети
