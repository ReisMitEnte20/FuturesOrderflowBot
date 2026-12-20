@echo off
rem PROJECT ALPHA IV: Dashboard-Export schreiben, dann Research-Backend (5035) und Research-UI (5900) in eigenen Fenstern starten.
rem Geschuetzte Ports 5034/5036/5899 werden NICHT benutzt; der ATAS-Listener dieser Instanz liegt auf 5037. Nur lesen, keine Orders.
title PROJECT ALPHA IV - Dashboard
cd /d "%~dp0"
if "%ALPHA4_PY%"=="" set "ALPHA4_PY=F:\FOB-Alpha\alpha4\venv\Scripts\python.exe"
set "PYTHONIOENCODING=utf-8"
"%ALPHA4_PY%" research\alpha4\run_alpha4.py dashboard || (echo Export fehlgeschlagen & pause & exit /b 1)
netstat -ano | findstr /R /C:":5035 .*LISTENING" >nul && (echo Port 5035 ist schon belegt - Backend wird nicht erneut gestartet.) || start "ALPHA IV Backend :5035" cmd /k "set FOB_ALPHA_HOME=F:\FOB-Alpha&& set ASPNETCORE_URLS=http://127.0.0.1:5035&& set AtasLive__Port=5037&& dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --no-launch-profile"
netstat -ano | findstr /R /C:":5900 .*LISTENING" >nul && (echo Port 5900 ist schon belegt - UI wird nicht erneut gestartet.) || start "ALPHA IV UI :5900" cmd /k "cd /d dashboard&& set VITE_API_URL=http://127.0.0.1:5035&& npx vite --port 5900 --strictPort --host 127.0.0.1"
echo.
echo Oeffnen: http://127.0.0.1:5900/alpha?view=a4command   (Backend braucht beim ersten Start ca. 30 s)
pause
