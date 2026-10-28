BrewStone — выделенный сервер для сетевой игры
==============================================

Ничего ставить не нужно: .NET уже внутри файла BrewStone.Server.

Запуск
------
  ./start.sh                         (Windows: start.bat; если сборка делалась на Windows: sh start.sh)
  ./start.sh --show-decks --cheats   с опциями

Сервер предлагает все встроенные форматы, игроки выбирают формат в лобби. Каждому формату
нужны данные карт его билда: при первом запуске сервер сам скачает их с HearthstoneJSON
(cards-cache/hsjson-<билд>-ruRU.json рядом с собой; сейчас это билды 22611 и 23576).
Если на сервере нет доступа в интернет, скопируйте эти файлы в cards-cache/ со своего
компьютера (из папки игры). Формат, для которого данных нет, сервер просто не предложит.

Опции
-----
  --port 7777                порт (откройте его в файрволе: sudo ufw allow 7777/tcp)
  --format ID[,ID...]        какие форматы предложить (по умолчанию все; первый выбран сразу);
                             none — без проверки колод. Пример: --format standard-2018-03,standard-2017-12
  --show-decks               игроки видят колоды друг друга в лобби
  --cheats                   панель читов для обоих
  --name "Мой сервер"        название сервера в лобби
  --data DIR                 папка с файлами данных вместо cards-cache/
  --data FILE                файл с данными карт (только вместе с одним --format)
  --lang ruRU                язык данных карт
  --no-download              не скачивать данные карт, только искать их рядом

Игроки в игре выбирают «Сетевая игра» → «Подключиться» и вводят адрес_сервера:7777.

Чтобы сервер работал после выхода из SSH
----------------------------------------
Проще всего: screen или tmux (screen -S brewstone ./start.sh, отключиться — Ctrl+A, D).

Или как служба systemd: /etc/systemd/system/brewstone.service

  [Unit]
  Description=BrewStone server
  After=network-online.target

  [Service]
  WorkingDirectory=/opt/brewstone-server
  ExecStart=/opt/brewstone-server/BrewStone.Server --show-decks
  Restart=on-failure
  User=brewstone

  [Install]
  WantedBy=multi-user.target

затем: sudo systemctl daemon-reload && sudo systemctl enable --now brewstone
логи:  journalctl -u brewstone -f
