<#
  Nur lesender Mitschnitt GENAU EINER Session mit Vorlauf (ATAS „OF Live Bridge (read-only)“ → TCP 127.0.0.1:5036 → artifacts/atas-capture/<UTC-Start>).
  Startet das API-Backend dieses Worktrees (enthält den Bridge-Empfänger), wartet bis Sessionende + Nachlauf, beendet es und prüft den Mitschnitt.
  Keine Orders, keine Broker-Verbindung, keine Änderung an ATAS oder am Workspace (nichts speichern).

  Voraussetzungen in ATAS (MNQ, Bridge-Instanz je Chart, Workspace NICHT speichern):
    - MNQ 1m  Scale 4  (vorhanden)          - MNQ 5m  Scale 6 (vorhanden)
    - MNQ 4RXV Scale 2 für London (vorhanden) bzw. Scale 4 für New York
    - NEU: ein MNQ-Chart mit Scale 1 (z. B. 1m, Scale 1) + Bridge  → liefert die Einzeltrades auf dem 0,25-Raster
      (gruppierte Charts liefern gruppierte Preise).
  Während der Aufnahme prüft check_sources.py ~3 min nach Empfangsbeginn und dann alle 15 min, ob alle vier Quellen Trades liefern
  und Trade für Trade zur Rohquelle passen (03.12.: dem MNQ-1m-Chart Scale 4 fehlte die Bridge – das wird jetzt früh gemeldet).

  Aufruf (Beispiel London 03.12., 110 min Vorlauf für Heavy Absorption):
    powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\capture-session.ps1 -Session London -Date 2026-12-03
  Mit Vorlauf ab Globex-Eröffnung 23:00 UTC des Vortags (deckt den Ladebereich des ATAS-1m-Charts, 1 Tag):
    powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\capture-session.ps1 -Session London -Date 2026-12-03 -FromGlobexOpen
#>
param(
  [ValidateSet('London', 'NewYork')][string]$Session = 'London',
  [Parameter(Mandatory = $true)][string]$Date,
  [int]$PreRunMinutes = 110,
  [int]$PostRunMinutes = 10,
  [switch]$FromGlobexOpen,
  [int]$ApiPort = 5035
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$proj = Join-Path $repo 'src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj'
$day = [datetime]::ParseExact($Date, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
# Sessionplan (config/sessions/london-newyork.example.json): lokale Börsenzeiten, sommerzeitrichtig nach UTC.
$plan = @{ London = @('GMT Standard Time', '08:00', '11:00', 2); NewYork = @('Eastern Standard Time', '09:30', '12:00', 4) }[$Session]
$tz = [TimeZoneInfo]::FindSystemTimeZoneById($plan[0])
$startUtc = [TimeZoneInfo]::ConvertTimeToUtc($day.Add([TimeSpan]::Parse($plan[1])), $tz)
$endUtc = [TimeZoneInfo]::ConvertTimeToUtc($day.Add([TimeSpan]::Parse($plan[2])), $tz)
$recStart = if ($FromGlobexOpen) { $day.AddDays(-1).Date.AddHours(22).AddMinutes(55) } else { $startUtc.AddMinutes(-$PreRunMinutes) }
$recEnd = $endUtc.AddMinutes($PostRunMinutes)
Write-Host ("Session {0} {1}: {2:HH:mm}–{3:HH:mm} UTC · 4RxV Scale {4} · Mitschnitt {5:dd.MM. HH:mm} → {6:dd.MM. HH:mm} UTC" -f $Session, $Date, $startUtc, $endUtc, $plan[3], $recStart, $recEnd)
if ([datetime]::UtcNow -gt $recEnd) { throw 'Das Sessionfenster liegt in der Vergangenheit.' }
if (Get-NetTCPConnection -LocalPort 5036 -State Listen -ErrorAction SilentlyContinue) { throw 'Port 5036 ist belegt – es empfängt bereits ein anderes Backend. Bitte zuerst beenden.' }
if (Get-NetTCPConnection -LocalPort $ApiPort -State Listen -ErrorAction SilentlyContinue) { throw "Port $ApiPort ist belegt." }

$wait = ($recStart - [datetime]::UtcNow)
if ($wait.TotalSeconds -gt 0) { Write-Host ("Warte bis {0:HH:mm} UTC ({1:N0} min) …" -f $recStart, $wait.TotalMinutes); Start-Sleep -Seconds ([int]$wait.TotalSeconds) }

dotnet build $proj -nologo -v q | Out-Null
$log = Join-Path $repo ("artifacts\capture-backend-{0:yyyyMMdd-HHmm}.log" -f [datetime]::UtcNow)
$p = Start-Process dotnet -ArgumentList @('run', '--no-build', '--project', "`"$proj`"", '--no-launch-profile', '--urls', "http://127.0.0.1:$ApiPort") `
  -WorkingDirectory $repo -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru -WindowStyle Hidden
Write-Host ("Empfänger läuft (PID {0}). In ATAS die Bridge-Charts verbinden lassen; Mitschnitt bis {1:HH:mm} UTC. Abbruch: Strg+C, dann Stop-Process {0}" -f $p.Id, $recEnd)
# Frühe Quellenprüfung während der Aufnahme (liest je Datei nur Kopf und Ende): erst ~3 min nach Empfangsbeginn, dann alle 15 min.
# „Verbunden“ reicht nicht – bei laufendem Markt müssen alle vier Quellen Trades liefern, deren Preise zur Scale-1-Rohquelle passen.
$capRoot = Join-Path $repo 'artifacts\atas-capture'
$checkLog = Join-Path $repo ("artifacts\capture-sources-{0:yyyyMMdd-HHmm}.log" -f [datetime]::UtcNow)
$nextCheck = [datetime]::UtcNow.AddMinutes(3)
try {
  while ([datetime]::UtcNow -lt $recEnd -and -not $p.HasExited) {
    Start-Sleep -Seconds 30
    if ([datetime]::UtcNow -ge $nextCheck) {
      $nextCheck = [datetime]::UtcNow.AddMinutes(15)
      $live = Get-ChildItem $capRoot -Directory -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTimeUtc -ge $recStart } | Sort-Object Name | Select-Object -Last 1
      if (-not $live) { Write-Host '!!! Quellenprüfung: noch kein Mitschnitt – ist in ATAS mindestens eine Bridge verbunden?' -ForegroundColor Red; continue }
      $out = & python -I (Join-Path $PSScriptRoot 'check_sources.py') $capRoot $live.Name $Session 2>&1
      $rc = $LASTEXITCODE
      $out | Add-Content -Path $checkLog -Encoding utf8
      $out | ForEach-Object { Write-Host $_ }
      if ($rc -eq 2) { Write-Host '!!! QUELLE FEHLT/STUMM/ABWEICHEND – jetzt in ATAS beheben (Aufnahme läuft weiter).' -ForegroundColor Red }
    }
  }
} finally {
  if (-not $p.HasExited) { Stop-Process -Id $p.Id; Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id)" -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.ProcessId -ErrorAction SilentlyContinue } }
}
$cap = Get-ChildItem $capRoot -Directory | Where-Object { $_.LastWriteTimeUtc -ge $recStart } | Sort-Object Name | Select-Object -Last 1
if (-not $cap) { throw 'Kein Mitschnitt entstanden – war die Bridge in ATAS verbunden?' }
Write-Host "Mitschnitt: $($cap.Name)"
python -I (Join-Path $PSScriptRoot 'check_capture.py') $capRoot $cap.Name $Session $Date ($recStart.ToString('yyyy-MM-ddTHH:mm:ss'))
