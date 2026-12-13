@echo off
rem PROJECT ALPHA: Referenz reproduzieren und alle registrierten Studien rechnen (nur Simulation, keine Orders, kein Broker).
rem Niedrige Prozessprioritaet; laeuft ATAS, wird die Parallelitaet automatisch halbiert. Forschungsdaten liegen in FOB_ALPHA_HOME (nicht auf C:).
title PROJECT ALPHA - Forschung
cd /d "%~dp0"
dotnet build src\TradingBot.AlphaLab\TradingBot.AlphaLab.csproj -c Release -v q -nologo || goto :fail
dotnet run --project src\TradingBot.AlphaLab -c Release --no-build -- repro || goto :repro
dotnet run --project src\TradingBot.AlphaLab -c Release --no-build -- study all %*
echo.
echo Fertig. Ergebnisse: Dashboard Research Lab (/alpha) bzw. runs\ im Forschungsordner.
pause
exit /b 0
:repro
echo REPRODUKTION ABWEICHEND - keine neue Forschung. Siehe Ausgabe oben.
pause
exit /b 1
:fail
echo Build fehlgeschlagen.
pause
exit /b 1
