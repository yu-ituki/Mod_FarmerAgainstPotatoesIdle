@echo off
setlocal

REM =====================================================================
REM  Edit GAME_DIR below to match your Farmer Against Potatoes Idle
REM  installation folder, or pass the path as an argument:
REM    config.bat "D:\SteamLibrary\steamapps\common\Farmer Against Potatoes Idle"
REM =====================================================================
set "GAME_DIR=C:\Program Files (x86)\Steam\steamapps\common\Farmer Against Potatoes Idle"

if not "%~1"=="" set "GAME_DIR=%~1"

if not exist "%GAME_DIR%\Farmer Against Potatoes Idle.exe" (
    echo [ERROR] Game executable not found in:
    echo   %GAME_DIR%
    echo.
    echo Please edit GAME_DIR in config.bat or pass the path as an argument:
    echo   config.bat "D:\SteamLibrary\steamapps\common\Farmer Against Potatoes Idle"
    exit /b 1
)

(
echo ^<Project^>
echo   ^<PropertyGroup^>
echo     ^<GameDir^>%GAME_DIR%^</GameDir^>
echo   ^</PropertyGroup^>
echo ^</Project^>
) > "%~dp0LocalPaths.props"

echo [OK] Generated LocalPaths.props with GameDir:
echo   %GAME_DIR%
echo.
echo You can now build with:
echo   dotnet build src\FAPI_QoLMod.csproj -c Release
endlocal
