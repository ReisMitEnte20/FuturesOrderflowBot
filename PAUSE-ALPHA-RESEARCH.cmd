@echo off
rem PROJECT ALPHA: laufende Studie nach dem aktuellen Block anhalten (Fortschritt bleibt erhalten).
cd /d "%~dp0"
dotnet run --project src\TradingBot.AlphaLab -c Release -- pause
"%SystemRoot%\System32\timeout.exe" /t 3 >nul
