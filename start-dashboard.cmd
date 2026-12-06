@echo off
rem Startet das Backtesting-Dashboard (nur lesend/Simulation, keine Orders) aus DIESEM Ordner:
rem   1) .NET-API-Host auf http://localhost:5034   (eigenes Fenster; laeuft er schon, wird er nicht doppelt gestartet)
rem   2) React-Oberflaeche auf http://127.0.0.1:5899 (eigenes Fenster; dito)
rem   3) oeffnet Backtesting -> Ergebnisse im Browser
rem Laeuft auf :5034/:5899 bereits ein Dashboard aus einem ANDEREN Ordner, zuerst dessen Fenster schliessen -
rem sonst zeigt der Browser den alten Stand. Beenden: die beiden Fenster schliessen.
setlocal
cd /d "%~dp0"
netstat -ano | findstr /r /c:":5034 .*LISTENING" >nul
if errorlevel 1 (
  start "FuturesOrderflowBot API :5034" cmd /k dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --launch-profile http
) else (
  echo API :5034 laeuft bereits - wird nicht neu gestartet.
)
netstat -ano | findstr /r /c:":5899 .*LISTENING" >nul
if errorlevel 1 (
  start "FuturesOrderflowBot UI :5899" cmd /k "cd /d dashboard && npm run dev"
) else (
  echo UI :5899 laeuft bereits - wird nicht neu gestartet.
)
echo Warte auf das Dashboard ...
powershell -NoProfile -Command "for($i=0;$i -lt 120;$i++){try{$null=Invoke-WebRequest -UseBasicParsing http://127.0.0.1:5034/api/backtest/mtf/runs -TimeoutSec 2;break}catch{Start-Sleep 1}}; for($i=0;$i -lt 60;$i++){try{$null=Invoke-WebRequest -UseBasicParsing http://127.0.0.1:5899 -TimeoutSec 2;break}catch{Start-Sleep 1}}"
start "" "http://127.0.0.1:5899/backtesting?view=results"
endlocal
