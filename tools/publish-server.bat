@echo off
rem Builds the dedicated server as a single file that runs without .NET installed,
rem and packs it with a start script, ready to copy to a VPS (Windows version of publish-server.sh):
rem
rem   tools\publish-server.bat                  win-x64
rem   tools\publish-server.bat linux-x64        for a Linux VPS (most of them)
rem   tools\publish-server.bat linux-arm64      ARM servers (Raspberry Pi, Oracle Ampere...)
rem
rem Result: build\brewstone-server-<runtime>\ and build\brewstone-server-<runtime>.zip (.tar.gz for Linux),
rem next to the client exports. Arguments after the runtime go to dotnet publish.
rem Card data is not included (it's Blizzard's): the server downloads it on first start.
setlocal EnableExtensions

set "runtime=%~1"
if "%runtime%"=="" set "runtime=win-x64"
for %%I in ("%~dp0..") do set "root=%%~fI"
set "name=brewstone-server-%runtime%"
set "out=%root%\build\%name%"
set "package=%root%\server\BrewStone.Server\Package"

set "extra="
if not "%~1"=="" shift
:collect
if "%~1"=="" goto collected
set extra=%extra% %1
shift
goto collect
:collected

if exist "%out%" rmdir /s /q "%out%"
dotnet publish "%root%\server\BrewStone.Server\BrewStone.Server.csproj" -c Release -r %runtime% -o "%out%"%extra%
if errorlevel 1 (
  echo dotnet publish failed.
  exit /b 1
)

if /i "%runtime:~0,4%"=="win-" (
  copy /y "%package%\start.bat" "%out%\" >nul
) else (
  rem The executable bit can't be set here: start.sh sets it itself, run it as: sh start.sh
  copy /y "%package%\start.sh" "%out%\" >nul
)
copy /y "%package%\README.txt" "%out%\README.txt" >nul

rem Debug symbols are embedded in the executable; the referenced projects' .pdb files aren't needed.
del /q "%out%\*.pdb" 2>nul

pushd "%root%\build"
if /i "%runtime:~0,4%"=="win-" (
  if exist "%name%.zip" del /q "%name%.zip"
  powershell -NoProfile -Command "Compress-Archive -Path '%name%' -DestinationPath '%name%.zip'"
  echo Done: build\%name%\ and build\%name%.zip
) else (
  tar -czf "%name%.tar.gz" "%name%"
  echo Done: build\%name%\ and build\%name%.tar.gz
  echo On the server: tar -xzf %name%.tar.gz, then: sh %name%/start.sh
)
popd
endlocal
