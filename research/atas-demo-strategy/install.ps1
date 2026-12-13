# Installiert den gebauten Demo-Adapter in den ATAS-Strategien-Ordner. Unterbricht NICHTS: Läuft ATAS, wird nur dann kopiert,
# wenn keine Datei gesperrt ist; sonst Abbruch mit Hinweis (ATAS erst schließen, wenn keine Aufnahme läuft).
#   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\install.ps1 [-StrategiesDir <Pfad>] [-WhatIf]
param(
    [string]$StrategiesDir = (Join-Path $env:APPDATA 'ATAS\Strategies'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'out'),
    [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $OutDir 'FobBr0DemoStrategy.dll'
$lib = Join-Path $OutDir 'FOB-Demo-lib'
if (-not (Test-Path $dll)) { throw "Nicht gebaut: $dll – zuerst build.ps1 ausführen." }
if (-not (Test-Path $StrategiesDir)) { throw "ATAS-Strategien-Ordner nicht gefunden: $StrategiesDir (ATAS einmal starten oder -StrategiesDir angeben)" }
Write-Host "Erkannter ATAS-Strategien-Ordner: $StrategiesDir"
$atas = Get-Process -Name 'OFT.Platform' -ErrorAction SilentlyContinue
if ($atas) { Write-Host "Hinweis: ATAS läuft (PID $($atas.Id)). Es wird nichts beendet. Neue Strategien erscheinen nach einem ATAS-Neustart, den du selbst wählst (nicht während einer Aufnahme)." }

$targetLib = Join-Path $StrategiesDir 'FOB-Demo-lib'
$targets = @((Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll')) + (Get-ChildItem $lib -Filter *.dll | ForEach-Object { Join-Path $targetLib $_.Name })
foreach ($t in $targets) {
    if (Test-Path $t) {
        try { $fs = [IO.File]::Open($t, 'Open', 'ReadWrite', 'None'); $fs.Close() }
        catch { throw "Gesperrt (ATAS hat die alte Version geladen): $t`nATAS schließen, wenn KEINE Aufnahme läuft, dann erneut installieren. Nichts wurde geändert." }
    }
}
if ($WhatIf) { $targets | ForEach-Object { Write-Host "würde schreiben: $_" }; return }
New-Item -ItemType Directory -Force -Path $targetLib | Out-Null
Copy-Item $dll $StrategiesDir -Force
Get-ChildItem $lib -Filter *.dll | Copy-Item -Destination $targetLib -Force
New-Item -ItemType Directory -Force -Path (Join-Path $targetLib 'config') | Out-Null
Copy-Item (Join-Path $lib 'config\*.json') (Join-Path $targetLib 'config') -Force
Copy-Item (Join-Path $OutDir 'manifest.json') (Join-Path $targetLib 'install-manifest.json') -Force
$m = Get-Content (Join-Path $OutDir 'manifest.json') -Raw | ConvertFrom-Json
Write-Host "Installiert: $($m.name) Version $($m.adapterVersion)+$($m.git)"
Write-Host "  $StrategiesDir\FobBr0DemoStrategy.dll"
Write-Host "  $targetLib\ ($((Get-ChildItem $targetLib -Filter *.dll).Count) Kern-Bibliotheken)"
Write-Host "Journal (wird beim ersten Start angelegt): $(Join-Path $env:APPDATA 'FOB\atas-demo')"
Write-Host "Deinstallieren: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'uninstall.ps1')`""
