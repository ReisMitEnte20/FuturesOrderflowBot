# FOB Demo-Start: Backend (:5034), Dashboard (:5899), ATAS, gemeinsamer Tick-Ordner, öffnet /demo.
# Aufruf über START-TRADING-DEMO.cmd im Repo-Hauptordner (Doppelklick).
#
# SICHERHEIT: Dieses Skript schaltet die Strategie NIE scharf, ändert keine Strategie-Einstellungen, sendet keine Orders und
# verbindet kein Konto. Gehandelt wird ausschließlich über ATAS im Simulator – scharf schalten nur von Hand in ATAS.
# Es löscht und verschiebt keine Aufnahmen. Es startet nichts doppelt.
param(
    [switch]$NoAtas,       # ATAS nicht starten
    [switch]$NoBrowser,    # Browser nicht öffnen
    [switch]$DryRun,       # nur prüfen und anzeigen, nichts starten, nichts schreiben
    [string]$AtasExe = 'C:\Program Files (x86)\ATAS Platform\OFT.Platform.exe'
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$api = 'http://127.0.0.1:5034'
$ui = 'http://127.0.0.1:5899'
$GB = 1GB

function Say([string]$tag, [string]$text, [ConsoleColor]$color = 'Gray') { Write-Host ("[{0,-7}] " -f $tag) -NoNewline -ForegroundColor $color; Write-Host $text }
function Ok([string]$t) { Say 'OK' $t Green }
function Info([string]$t) { Say 'INFO' $t Cyan }
function Warn([string]$t) { Say 'ACHTUNG' $t Yellow }
function Fail([string]$t) { Say 'FEHLER' $t Red }

function Test-Port([int]$port) {
    try { return [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction Stop) }
    catch {
        $c = New-Object Net.Sockets.TcpClient
        try { $c.Connect('127.0.0.1', $port); return $true } catch { return $false } finally { $c.Dispose() }
    }
}
function Get-PortOwner([int]$port) {
    try {
        $c = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction Stop | Select-Object -First 1
        $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$($c.OwningProcess)"
        return "$($proc.ExecutablePath) $($proc.CommandLine)"
    } catch { return '' }
}
function Get-Json([string]$url) { try { return Invoke-RestMethod -Uri $url -TimeoutSec 5 } catch { return $null } }
function Wait-Url([string]$url, [int]$seconds) {
    $end = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $end) {
        try { Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5 | Out-Null; return $true } catch { Start-Sleep -Seconds 2 }
    }
    return $false
}

Write-Host ''
Write-Host '  FOB Demo-Bot · Start für den ATAS-Simulator' -ForegroundColor White
Write-Host '  Die Strategie wird NICHT scharf geschaltet. Orders nur an ein ATAS-Simulator-Portfolio, nie an Prop- oder Echtgeldkonten.' -ForegroundColor White
if ($DryRun) { Write-Host '  PROBELAUF: es wird nichts gestartet und nichts geschrieben.' -ForegroundColor Yellow }
Write-Host ''

# ---------------------------------------------------------------- 1. Quellstand
try {
    $head = (& git -C $repo rev-parse --short HEAD 2>$null)
    $branch = (& git -C $repo rev-parse --abbrev-ref HEAD 2>$null)
    $main = (& git -C $repo rev-parse --short origin/main 2>$null)
    $dirty = (& git -C $repo status --porcelain --untracked-files=no 2>$null)
    if ($head) {
        if ($main -and $head -ne $main) { Warn "Quellstand $branch@$head weicht vom zuletzt geholten origin/main ($main) ab." } else { Ok "Quellstand $branch@$head" }
        if ($dirty) { Warn 'Es gibt ungespeicherte Änderungen im Repo (Backend/Dashboard laufen mit diesem Stand).' }
    }
} catch { Info 'git nicht gefunden – Quellstand nicht geprüft.' }

# ---------------------------------------------------------------- 2. Speicherort für Tickdaten (gemeinsam für Recorder + Backend)
$cfgDir = Join-Path $env:APPDATA 'FOB'
$cfgFile = Join-Path $cfgDir 'fob-local.json'
$cfg = $null
if (Test-Path $cfgFile) { try { $cfg = Get-Content $cfgFile -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Warn "fob-local.json ist ungültig – wird neu angelegt (alte Datei bleibt als .bak erhalten)."; if (-not $DryRun) { Copy-Item $cfgFile "$cfgFile.bak" -Force } } }
$root = $null
if ($env:FOB_TICKS) { $root = $env:FOB_TICKS; Info "Umgebungsvariable FOB_TICKS gesetzt – sie hat Vorrang: $root" }
elseif ($cfg -and $cfg.ticksRoot -and (Test-Path (Split-Path -Qualifier $cfg.ticksRoot))) { $root = $cfg.ticksRoot; Ok "Tick-Ordner (bestehende Einstellung): $root" }
else {
    $sys = $env:SystemDrive
    $cands = Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | Where-Object {
        $_.FileSystem -eq 'NTFS' -and $_.VolumeName -notmatch 'FACTORY|RECOVERY|IMAGE|SYSTEM' -and
        -not ($_.DeviceID -eq $sys -and $_.FreeSpace -lt 50 * $GB)
    } | Sort-Object FreeSpace -Descending
    $best = $cands | Select-Object -First 1
    if (-not $best -or $best.FreeSpace -lt 20 * $GB) {
        Fail 'Kein internes NTFS-Laufwerk mit mindestens 20 GB frei gefunden. Bitte Platz schaffen oder FOB_TICKS setzen.'
        $root = Join-Path $env:USERPROFILE 'FOB-Ticks'
    } else {
        $root = Join-Path ($best.DeviceID + '\') 'FOB-Ticks'
        Ok ("Tick-Ordner gewählt: {0}  ({1:N1} GB frei auf {2})" -f $root, ($best.FreeSpace / $GB), $best.DeviceID)
    }
    if (-not $DryRun) {
        New-Item -ItemType Directory -Force -Path $cfgDir | Out-Null
        $obj = [ordered]@{}
        if ($cfg) { foreach ($p in $cfg.PSObject.Properties) { $obj[$p.Name] = $p.Value } }
        $obj['ticksRoot'] = $root
        $obj['note'] = 'Gemeinsamer Tick-Ordner für FOB Tick-Recorder (ATAS) und Backend. Angelegt von START-TRADING-DEMO.cmd.'
        $json = $obj | ConvertTo-Json
        [IO.File]::WriteAllText($cfgFile, $json, (New-Object Text.UTF8Encoding($false)))
        Ok "Einstellung gespeichert: $cfgFile"
    }
}
if (-not $DryRun -and -not (Test-Path $root)) { New-Item -ItemType Directory -Force -Path $root | Out-Null }
try {
    $drv = New-Object IO.DriveInfo((Split-Path -Qualifier $root))
    $free = $drv.AvailableFreeSpace / $GB
    if ($free -lt 5) { Fail ("Nur {0:N1} GB frei auf {1} – der Recorder pausiert unter 5 GB. Platz schaffen!" -f $free, $drv.Name) }
    elseif ($free -lt 20) { Warn ("Nur {0:N1} GB frei auf {1} – wird knapp (Warnung unter 20 GB)." -f $free, $drv.Name) }
    else { Ok ("{0:N1} GB frei auf {1}" -f $free, $drv.Name) }
} catch { Warn "Laufwerk von $root nicht lesbar." }
$old = Join-Path $env:USERPROFILE 'FOB-Ticks'
if ((Test-Path $old) -and ($old.TrimEnd('\') -ne $root.TrimEnd('\'))) { Info "Ältere Aufnahmen in $old bleiben unverändert dort (nichts wird verschoben oder gelöscht)." }

# ---------------------------------------------------------------- 2a. Vorwärtsregister: Bridge-Mitschnitte + zentrales Register (docs/FORWARD_OPERATIONS.md)
$fwdFile = Join-Path $env:APPDATA 'FOB\forward-register.json'
$capRoot = Join-Path $repo 'artifacts\atas-capture'
$fwd = $null
if (Test-Path $fwdFile) {
    try { $fwd = Get-Content $fwdFile -Raw -Encoding UTF8 | ConvertFrom-Json; if ($fwd.captureRoot) { $capRoot = $fwd.captureRoot } } catch { Warn "forward-register.json unlesbar: $($_.Exception.Message)" }
    if ($fwd -and $fwd.registerDir -and -not ($fwd.registerDir.TrimEnd('\') -like "$($repo.TrimEnd('\'))\*")) { Info "Zentrales Vorwärtsregister liegt in einem anderen Worktree ($($fwd.registerDir)) – ein hier neu gestartetes Backend nutzt dessen artifacts-Ordner (Artifacts:Root)." }
    elseif ($fwd) { Ok 'Vorwärtsregister: zentral in diesem Ordner – automatischer Import nach jedem Sessionende.' }
} else { Info 'Keine Festlegung des Vorwärtsregisters (%APPDATA%\FOB\forward-register.json) – Import nur per Knopf „Neue Sessions einlesen“.' }
try {
    $cfree = (New-Object IO.DriveInfo((Split-Path -Qualifier $capRoot))).AvailableFreeSpace / $GB
    if ($cfree -lt 5) { Fail ("Bridge-Mitschnitte {0}: nur {1:N1} GB frei – Platz schaffen!" -f $capRoot, $cfree) }
    elseif ($cfree -lt 20) { Warn ("Bridge-Mitschnitte {0}: nur {1:N1} GB frei (die Bridge schreibt je Handelstag etwa 1–3 GB)." -f $capRoot, $cfree) }
    else { Ok ("Bridge-Mitschnitte: {0} ({1:N1} GB frei)" -f $capRoot, $cfree) }
} catch { Warn "Laufwerk der Bridge-Mitschnitte ($capRoot) nicht lesbar." }

# ---------------------------------------------------------------- 2b. Front-Kontrakt aus dem CME-Rollkalender (dieselbe Datei wie Adapter, Recorder, Dashboard)
$front = $null
try {
    $icfg = @('mnq.local.json', 'mnq.json', 'mnq.example.json') | ForEach-Object { Join-Path $repo "config\instruments\$_" } | Where-Object { Test-Path $_ } | Select-Object -First 1
    $sym = (Get-Content $icfg -Raw -Encoding UTF8 | ConvertFrom-Json).symbol
    $cal = Get-Content (Join-Path $repo 'config\calendars\cme-equity-rolls.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $et = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTime]::UtcNow, 'Eastern Standard Time')
    $day = if ($et.Hour -ge 18) { $et.Date.AddDays(1) } else { $et.Date }      # CME-Handelstag beginnt 18:00 ET
    if ($day.DayOfWeek -eq 'Saturday') { $day = $day.AddDays(2) } elseif ($day.DayOfWeek -eq 'Sunday') { $day = $day.AddDays(1) }
    foreach ($r in $cal.rolls) {
        $roll = [DateTime]::ParseExact($r.rollDate, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
        if ($day -lt $roll) { $front = $sym + $r.contract.Substring(0, 1) + $r.contract.Substring(2, 1); $frontRoll = $roll; break }
    }
    if ($front) { Ok ("Handelstag {0:ddd dd.MM.yyyy}: Front-Kontrakt {1} laut CME-Rollkalender (Front bis zum Rolltermin {2:dd.MM.yyyy}). In ATAS GENAU diesen Monatskontrakt wählen, nicht den Endloskontrakt '{3}'." -f $day, $front, $frontRoll, $sym) }
    else { Fail 'CME-Rollkalender (config\calendars\cme-equity-rolls.json) ist abgelaufen – Kalender ergänzen; bis dahin sperrt die Strategie.' }
} catch { Warn 'CME-Rollkalender nicht lesbar – in ATAS den aktuellen Monatskontrakt wählen (die Strategie sperrt ohne Kalender).' }

# ---------------------------------------------------------------- 3. Installierte ATAS-Bausteine
$strat = Join-Path $env:APPDATA 'ATAS\Strategies'
$man = Join-Path $strat 'FOB-Demo-lib\install-manifest.json'
$want = (Select-String -Path (Join-Path $repo 'research\atas-demo-strategy\FobBr0DemoStrategy.cs') -Pattern 'AdapterVersion = "([^"]+)"').Matches[0].Groups[1].Value
if (Test-Path $man) {
    $m = Get-Content $man -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($m.adapterVersion -eq $want) { Ok "Demo-Strategie installiert: $($m.adapterVersion)+$($m.git)" }
    else { Warn "Demo-Strategie installiert: $($m.adapterVersion), Repo hat $want. Bei geschlossenem ATAS: powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\build.ps1, danach install.ps1" }
} else { Warn 'Demo-Strategie ist nicht installiert: ATAS schließen, dann research\atas-demo-strategy\build.ps1 und install.ps1 ausführen.' }
$recDll = Join-Path $env:APPDATA 'ATAS\Indicators\FobTickRecorder.dll'
$recWant = (Select-String -Path (Join-Path $repo 'research\atas-tick-recorder\FobTickRecorder.cs') -Pattern 'RecorderVersion = "([^"]+)"').Matches[0].Groups[1].Value
if (Test-Path $recDll) {
    $rv = (Get-Item $recDll).VersionInfo.ProductVersion
    if ($rv -like "$recWant*") { Ok "Tick-Recorder installiert: $rv" } else { Warn "Tick-Recorder installiert: $rv, Repo hat $recWant. Bei geschlossenem ATAS neu bauen (research\atas-tick-recorder\build.ps1) und kopieren." }
} else { Warn 'Tick-Recorder ist nicht installiert (research\atas-tick-recorder\build.ps1, dann DLL nach %APPDATA%\ATAS\Indicators kopieren).' }
if ((Test-Path $recDll) -and ((Get-Item $recDll).VersionInfo.ProductVersion -like '1.3.0*')) {
    Warn 'Tick-Recorder 1.3.0 hat einen bekannten Fehler: Nach dem Nachladen beim ATAS-Start löscht das Zusammenführen die offene Live-Datei – danach gehen Live-Ticks verloren. 1.3.1 behebt das (Installation nur bei geschlossenem ATAS).'
}
# PULSE R5 Guard 125 (getrennt von B/R0; teilt sich die Order-Sperre je Sim-Konto mit B/R0 – nur eine von beiden kann Orders senden)
$pulseDll = Join-Path $strat 'FobPulseGuard.dll'
$pulseBuild = Join-Path $repo 'research\atas-pulse-guard\out\FobPulseGuard.dll'
if (Test-Path $pulseDll) {
    $ph = (Get-FileHash $pulseDll -Algorithm SHA256).Hash
    if ((Test-Path $pulseBuild) -and ((Get-FileHash $pulseBuild -Algorithm SHA256).Hash -eq $ph)) { Ok "PULSE R5 Guard 125 installiert (entspricht dem Repo-Build, $($ph.Substring(0,12))…)" }
    else { Info "PULSE R5 Guard 125 installiert ($($ph.Substring(0,12))…, Stand $((Get-Item $pulseDll).LastWriteTime.ToString('dd.MM. HH:mm'))) – nicht der aktuelle Repo-Build. Aktualisieren nur flach/nicht scharf: research\atas-pulse-guard\Install.ps1" }
} else { Info 'PULSE R5 Guard 125 ist nicht installiert (optional; docs\PULSE_INSTALLATION.md).' }

# ---------------------------------------------------------------- 4. Backend
if (Test-Port 5034) {
    if (Get-Json "$api/api/demo/control") { Ok 'Backend läuft bereits (:5034) – nicht erneut gestartet.' }
    elseif (Get-Json "$api/api/demo/now") { Warn 'Ein älteres Backend läuft auf :5034 (ohne Kontrollzentrale). Fenster „FOB Backend“ schließen und START-TRADING-DEMO erneut starten.' }
    else { Warn 'Port 5034 ist belegt, antwortet aber nicht wie das FOB-Backend. Bitte das andere Programm beenden.' }
} elseif ($DryRun) { Info 'würde Backend starten (:5034)' }
else {
    Info 'Starte Backend (eigenes Fenster, erster Start baut ~1 Minute) …'
    # Zentrales Forward-Register (Marker %APPDATA%\FOB\forward-register.json): liegt es in einem anderen Worktree, liest das Backend
    # dessen artifacts-Ordner (Artifacts:Root), damit Register, Auto-Import und P1-Referenz nicht doppelt entstehen. Nichts wird kopiert.
    $artRoot = $null
    $marker = Join-Path $env:APPDATA 'FOB\forward-register.json'
    if (Test-Path $marker) {
        try {
            $rd = (Get-Content $marker -Raw -Encoding UTF8 | ConvertFrom-Json).registerDir
            if ($rd) { $cand = (Resolve-Path (Join-Path $rd '..\..\..') -ErrorAction Stop).Path; if ((Split-Path $cand -Leaf) -eq 'artifacts' -and $cand -ne (Join-Path $repo 'artifacts')) { $artRoot = $cand } }
        } catch { Warn "Register-Marker nicht lesbar – Backend nutzt den eigenen artifacts-Ordner." }
    }
    $envSet = if ($artRoot) { Info "Zentrales Register: $artRoot"; "`$env:Artifacts__Root = '$artRoot'; " } else { '' }
    $cmd = "Set-Location '$repo'; `$host.UI.RawUI.WindowTitle = 'FOB Backend :5034 (nicht schließen)'; ${envSet}dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --launch-profile http"
    Start-Process powershell -ArgumentList '-NoExit', '-NoProfile', '-Command', $cmd -WorkingDirectory $repo | Out-Null
}

# ---------------------------------------------------------------- 5. Dashboard
if (Test-Port 5899) {
    $own = Get-PortOwner 5899
    if ($own -and $own -notlike "*$repo*") { Warn "Port 5899 gehört zu einem anderen Ordner: $own – dort fehlt evtl. die Kontrollzentrale. Das andere Dashboard-Fenster schließen und erneut starten." }
    else { Ok 'Dashboard läuft bereits (:5899) – nicht erneut gestartet.' }
}
elseif ($DryRun) { Info 'würde Dashboard starten (:5899)' }
else {
    $dash = Join-Path $repo 'dashboard'
    $install = if (Test-Path (Join-Path $dash 'node_modules')) { '' } else { 'npm install; ' }
    if ($install) { Info 'Dashboard: einmalig npm install …' }
    Info 'Starte Dashboard (eigenes Fenster) …'
    $cmd = "Set-Location '$dash'; `$host.UI.RawUI.WindowTitle = 'FOB Dashboard :5899 (nicht schließen)'; ${install}npm run dev"
    Start-Process powershell -ArgumentList '-NoExit', '-NoProfile', '-Command', $cmd -WorkingDirectory $dash | Out-Null
}

# ---------------------------------------------------------------- 6. ATAS
$atas = Get-Process -Name 'OFT.Platform' -ErrorAction SilentlyContinue
if ($atas) { Ok 'ATAS läuft bereits – nicht erneut gestartet.' }
elseif ($NoAtas) { Info 'ATAS-Start übersprungen (-NoAtas).' }
elseif (-not (Test-Path $AtasExe)) { Fail "ATAS nicht gefunden: $AtasExe" }
elseif ($DryRun) { Info 'würde ATAS starten' }
else { Info 'Starte ATAS …'; Start-Process -FilePath $AtasExe -WorkingDirectory (Split-Path $AtasExe) | Out-Null }

# ---------------------------------------------------------------- 7. Warten und /demo öffnen
if (-not $DryRun) {
    Info 'Warte auf Backend …'
    if (Wait-Url "$api/api/demo/control" 240) { Ok 'Backend antwortet.' } else { Fail 'Backend antwortet nicht – Fenster „FOB Backend“ prüfen.' }
    Info 'Warte auf Dashboard …'
    if (Wait-Url "$ui/" 120) { Ok 'Dashboard antwortet.' } else { Fail 'Dashboard antwortet nicht – Fenster „FOB Dashboard“ prüfen.' }
    if (-not $NoBrowser) { Start-Process "$ui/" | Out-Null; Ok "Geöffnet: $ui/ (Kommandozentrale)" }
}

$c = Get-Json "$api/api/demo/control"
Write-Host ''
if ($c) {
    $color = switch ($c.overall) { 'ok' { 'Green' } 'warn' { 'Yellow' } default { 'Red' } }
    Write-Host "  Kontrollzentrale: $($c.headline)" -ForegroundColor $color
    foreach ($x in ($c.checks | Where-Object { $_.state -eq 'bad' } | Select-Object -First 4)) { Write-Host "   ✕ $($x.label): $($x.hint)" -ForegroundColor Red }
} else { Write-Host '  Kontrollzentrale noch nicht erreichbar.' -ForegroundColor Yellow }
$o = Get-Json "$api/api/cc/overview"
if ($o) {
    Write-Host ''
    Write-Host '  Kommandozentrale (read-only):' -ForegroundColor White
    foreach ($i in ($o.infra | Where-Object { $_.state -in 'error', 'warn' })) { Write-Host "   ! $($i.label): $($i.value)$(if ($i.detail) { ' – ' + $i.detail })" -ForegroundColor Yellow }
    foreach ($st in $o.strategies) {
        $sc = if ($st.orderCapable) { 'Green' } elseif ($st.stale -or $st.status -eq 'ERROR') { 'Yellow' } else { 'Gray' }
        Write-Host ("   {0,-22} {1,-18} {2}" -f $st.id, $st.status, $st.statusText) -ForegroundColor $sc
    }
    Write-Host "   Orderfähig: $($o.bots.orderCapable) · scharf: $($o.bots.armed) (scharf schalten nur bewusst in ATAS)" -ForegroundColor White
}
Write-Host ''
$fc = if ($front) { $front } else { 'MNQ-Monatskontrakt' }
Write-Host ('  In ATAS: ' + $fc + '-Chart 1 Minute, Scale 1 · Strategie „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ (Simulator-Portfolio, Kennung eintragen)') -ForegroundColor White
Write-Host '  · Indikator „FOB Tick-Recorder (nur lesend)“ (Speicherordner leer lassen). Scharf schalten nur bewusst in ATAS.' -ForegroundColor White
Write-Host '  · PULSE R5 Guard 125 als eigene Strategie, zunächst NICHT scharf. Je Simulator-Portfolio nur EINE Strategie scharf.' -ForegroundColor White
Write-Host "  Kommandozentrale: $ui/   ·   Recorder-Watchdog: $ui/health   ·   Demo-Status: $ui/demo" -ForegroundColor White
Write-Host ''
