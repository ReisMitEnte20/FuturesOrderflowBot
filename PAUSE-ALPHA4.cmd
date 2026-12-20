@echo off
rem PROJECT ALPHA IV: Laufende Kette nach dem aktuellen Schritt anhalten.
rem Nur Simulation/Research: keine Orders, kein Broker, keine gekauften Daten. Forschungsdaten auf F:\FOB-Alpha\alpha4.
title PROJECT ALPHA IV - Pause
cd /d "%~dp0"
if "%ALPHA4_PY%"=="" set "ALPHA4_PY=F:\FOB-Alpha\alpha4\venv\Scripts\python.exe"
if not exist "%ALPHA4_PY%" (echo Python-venv fehlt: %ALPHA4_PY% & pause & exit /b 1)
set "PYTHONIOENCODING=utf-8"
"%ALPHA4_PY%" research\alpha4\run_alpha4.py pause %*
set RC=%ERRORLEVEL%
echo.
echo Fertig (Code %RC%). Status: ALPHA4-STATUS.cmd

exit /b %RC%
