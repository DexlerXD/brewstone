@echo off
rem Starts the BrewStone server. Options: --port 7777 --format standard-2018-03,standard-2017-12 --cheats --show-decks
cd /d "%~dp0"
BrewStone.Server.exe %*
pause
