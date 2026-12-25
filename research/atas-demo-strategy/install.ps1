# Installiert den gebauten Demo-Adapter in den ATAS-Strategien-Ordner. Unterbricht NICHTS: Läuft ATAS, wird nur dann kopiert,
# wenn keine Datei gesperrt ist; sonst Abbruch mit Hinweis (ATAS erst schließen, wenn keine Aufnahme läuft).
#   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\install.ps1 [-StrategiesDir <Pfad>] [-WhatIf] [-AdapterOnly]
# -AdapterOnly: nur FobBr0DemoStrategy.dll tauschen (ATAS lädt sie als Byte-Array, sie ist nie gesperrt). Erlaubt NUR, wenn die gebauten
#   Kern-Bibliotheken Byte für Byte den installierten entsprechen (SHA-256 laut install-manifest.json) – sonst Abbruch, nichts geändert.
param(
    [string]$StrategiesDir = (Join-Path $env:APPDATA 'ATAS\Strategies'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'out'),
    [switch]$WhatIf,
    [switch]$SkipLoadCheck,  # Ladeprüfung wie ATAS überspringen (nur wenn keine ATAS-Plattform/.NET-10-Laufzeit vorhanden ist)
    [switch]$AdapterOnly
)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $OutDir 'FobBr0DemoStrategy.dll'
$lib = Join-Path $OutDir 'FOB-Demo-lib'
if (-not (Test-Path $dll)) { throw "Nicht gebaut: $dll – zuerst build.ps1 ausführen." }
if (-not (Test-Path $StrategiesDir)) { throw "ATAS-Strategien-Ordner nicht gefunden: $StrategiesDir (ATAS einmal starten oder -StrategiesDir angeben)" }
Write-Host "Erkannter ATAS-Strategien-Ordner: $StrategiesDir"
$atas = Get-Process -Name 'OFT.Platform' -ErrorAction SilentlyContinue
if ($atas) {
    Write-Host "Hinweis: ATAS läuft (PID $($atas.Id)). Es wird nichts beendet."
    # ATAS 8.0.16: Bei geänderter Strategie-DLL erscheint unten rechts in der Statusleiste (neben der Lizenz-Info) ein Chart-Symbol – nur dann, und
    # nicht per UI-Automation sichtbar. Klick lädt die Strategien neu, ohne ATAS-Neustart und ohne Lücke in der Tickaufnahme (geprüft 21.12.2026).
    Write-Host "  Geänderter Adapter: in ATAS unten rechts in der Statusleiste das Chart-Symbol neben der Lizenz-Info klicken (lädt Strategien neu, kein Neustart)."
    Write-Host "  Danach die Strategie im Dialog „Chart strategien“ wieder starten (ATAS stoppt sie beim Neuladen). Neue Kern-Bibliotheken (FOB-Demo-lib) brauchen weiter einen Neustart."
}

$targetLib = Join-Path $StrategiesDir 'FOB-Demo-lib'
$targets = @((Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll')) + (Get-ChildItem $lib -Filter *.dll | ForEach-Object { Join-Path $targetLib $_.Name })
if ($AdapterOnly) {
    $installed = $null
    try { $installed = Get-Content (Join-Path $targetLib 'install-manifest.json') -Raw | ConvertFrom-Json } catch { }
    if (-not $installed) { throw "-AdapterOnly: keine install-manifest.json in $targetLib – vollständige Installation nötig (ATAS geschlossen). Nichts geändert." }
    foreach ($f in (Get-ChildItem $lib -Filter *.dll)) {
        $want = ($installed.files | Where-Object { $_.path -eq "FOB-Demo-lib\$($f.Name)" }).sha256
        $have = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
        if ($want -ne $have) { throw "-AdapterOnly: Kern-Bibliothek $($f.Name) weicht von der installierten ab – vollständige Installation nötig (ATAS geschlossen, keine Aufnahme). Nichts geändert." }
    }
    foreach ($c in (Get-ChildItem (Join-Path $lib 'config') -Filter *.json)) {
        $inst = Join-Path $targetLib "config\$($c.Name)"
        if (-not (Test-Path $inst) -or (Get-FileHash $inst).Hash -ne (Get-FileHash $c.FullName).Hash) { throw "-AdapterOnly: Konfiguration $($c.Name) weicht ab – vollständige Installation nötig. Nichts geändert." }
    }
    Write-Host "Kern-Bibliotheken und Konfiguration identisch mit der Installation – nur der Adapter wird getauscht."
    $targets = @((Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll'))
}
foreach ($t in $targets) {
    if (Test-Path $t) {
        try { $fs = [IO.File]::Open($t, 'Open', 'ReadWrite', 'None'); $fs.Close() }
        catch { throw "Gesperrt (ATAS hat die alte Version geladen): $t`nATAS schließen, wenn KEINE Aufnahme läuft, dann erneut installieren. Nichts wurde geändert." }
    }
}
# Sicherung der bisherigen Installation – außerhalb der ATAS-Ordner, damit ATAS sie nicht als Strategie lädt.
$oldDll = Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll'
$backup = $null
if (Test-Path $oldDll) {
    $oldVer = 'unbekannt'
    try { $oldVer = (Get-Content (Join-Path $targetLib 'install-manifest.json') -Raw | ConvertFrom-Json).adapterVersion } catch { }
    $backup = Join-Path $env:APPDATA ('FOB\atas-demo-install-backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + "-v$oldVer")
}
if ($WhatIf) { if ($backup) { Write-Host "würde sichern nach: $backup" }; $targets | ForEach-Object { Write-Host "würde schreiben: $_" }; return }
if ($backup) {
    New-Item -ItemType Directory -Force -Path $backup | Out-Null
    Copy-Item $oldDll $backup -Force
    if (Test-Path $targetLib) { Copy-Item $targetLib (Join-Path $backup 'FOB-Demo-lib') -Recurse -Force }
    Write-Host "Sicherung der bisherigen Installation: $backup"
    Write-Host "  Zurück: FobBr0DemoStrategy.dll und FOB-Demo-lib aus diesem Ordner nach $StrategiesDir kopieren (ATAS geschlossen)."
}
New-Item -ItemType Directory -Force -Path $targetLib | Out-Null
Copy-Item $dll $StrategiesDir -Force
if (-not $AdapterOnly) {
    Get-ChildItem $lib -Filter *.dll | Copy-Item -Destination $targetLib -Force
    New-Item -ItemType Directory -Force -Path (Join-Path $targetLib 'config') | Out-Null
    Copy-Item (Join-Path $lib 'config\*.json') (Join-Path $targetLib 'config') -Force
}
Copy-Item (Join-Path $OutDir 'manifest.json') (Join-Path $targetLib 'install-manifest.json') -Force
$m = Get-Content (Join-Path $OutDir 'manifest.json') -Raw | ConvertFrom-Json
Write-Host "Installiert: $($m.name) Version $($m.adapterVersion)+$($m.git)"
Write-Host "  $StrategiesDir\FobBr0DemoStrategy.dll"
Write-Host "  $targetLib\ ($((Get-ChildItem $targetLib -Filter *.dll).Count) Kern-Bibliotheken)"
Write-Host "Journal (wird beim ersten Start angelegt): $(Join-Path $env:APPDATA 'FOB\atas-demo')"
# Ladeprüfung wie ATAS: DLL aus Byte-Array (Assembly.Location leer) + parameterloser Konstruktor. Erkennt fehlende Kern-Bibliotheken
# VOR dem ATAS-Start (bis 1.3.1 blieb „Hinzufügen“ deshalb grau). Keine Orders, keine Verbindung.
if (-not $SkipLoadCheck) {
    $chkOut = Join-Path $OutDir 'loadcheck'
    & dotnet build (Join-Path $PSScriptRoot 'loadcheck\LoadCheck.csproj') -c Release -o $chkOut -nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Warning 'Ladeprüfung konnte nicht gebaut werden – Installation ist erfolgt, aber ungeprüft.' }
    else {
        $env:DOTNET_ROLL_FORWARD = 'LatestMajor'
        & dotnet (Join-Path $chkOut 'LoadCheck.dll') (Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll') 'FobBr0DemoStrategy' | ForEach-Object { Write-Host "  [Ladeprüfung] $_" }
        $rc = $LASTEXITCODE
        Remove-Item Env:\DOTNET_ROLL_FORWARD -ErrorAction SilentlyContinue
        if ($rc -ne 0) { throw "Ladeprüfung FEHLGESCHLAGEN: ATAS könnte die Strategie nicht hinzufügen. Sicherung: $backup" }
    }
}
Write-Host "Deinstallieren: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'uninstall.ps1')`""
