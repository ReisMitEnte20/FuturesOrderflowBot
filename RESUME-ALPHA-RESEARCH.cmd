@echo off
rem PROJECT ALPHA: Pause aufheben. Eine gestoppte Studie mit START-ALPHA-RESEARCH.cmd bzw. START-ALPHA-OPTIMIZER.cmd neu starten.
cd /d "%~dp0"
dotnet run --project src\TradingBot.AlphaLab -c Release -- resume
"%SystemRoot%\System32\timeout.exe" /t 3 >nul
