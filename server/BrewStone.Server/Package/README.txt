BrewStone — выделенный сервер для сетевой игры
==============================================

Ничего ставить не нужно: .NET уже внутри файла BrewStone.Server.

Запуск
------
  ./start.sh                         (Windows: start.bat; если сборка делалась на Windows: sh start.sh)
  ./start.sh --show-decks --cheats   с опциями

При первом запуске сервер сам скачает данные карт (build 22611, ruRU) с HearthstoneJSON
в папку cards-cache/ рядом с собой. Если на сервере нет доступа в интернет, скопируйте
туда файл cards-cache/hsjson-22611-ruRU.json со своего компьютера (из папки игры) или
укажите путь: --data /путь/к/файлу.json

Опции
-----
  --port 7777                порт (откройте его в файрволе: sudo ufw allow 7777/tcp)
  --format standard-2017-12  формат колод; none — без проверки колод
  --show-decks               игроки видят колоды друг друга в лобби
  --cheats                   панель читов для обоих
  --name "Мой сервер"        название сервера в лобби
  --data FILE                файл с данными карт
  --build 22611 --lang ruRU  какие данные карт скачать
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
