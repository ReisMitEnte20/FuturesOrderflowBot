@echo off
rem FOB Demo-Bot: startet Backend, Dashboard und ATAS (falls geschlossen), richtet den Tick-Ordner ein und oeffnet /demo.
rem Schaltet die Strategie NIE scharf. Orders nur ueber ATAS an ein ATAS-Simulator-Portfolio.
title FOB Demo-Start
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start-trading-demo.ps1" %*
echo.
pause
