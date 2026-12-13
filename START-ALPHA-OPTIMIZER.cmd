@echo off
rem PROJECT ALPHA: breite Suche ALPHA-008 (Latin Hypercube, 10.000 Konfigurationen). Fortsetzbar: fertige Versuche werden uebersprungen.
rem Pausieren: PAUSE-ALPHA-RESEARCH.cmd  ·  Fortsetzen: RESUME-ALPHA-RESEARCH.cmd  ·  Optionen z. B. --threads 8 --priority idle
title PROJECT ALPHA - Optimizer
cd /d "%~dp0"
dotnet build src\TradingBot.AlphaLab\TradingBot.AlphaLab.csproj -c Release -v q -nologo || goto :fail
dotnet run --project src\TradingBot.AlphaLab -c Release --no-build -- study ALPHA-008 %*
echo.
pause
exit /b 0
:fail
echo Build fehlgeschlagen.
pause
exit /b 1
