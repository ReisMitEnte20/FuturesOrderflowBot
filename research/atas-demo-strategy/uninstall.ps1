# Entfernt den Demo-Adapter aus dem ATAS-Strategien-Ordner. Das Journal (%APPDATA%\FOB\atas-demo) bleibt erhalten.
# Läuft ATAS und hält die DLL, wird abgebrochen (nichts beenden, keine Aufnahme unterbrechen).
param([string]$StrategiesDir = (Join-Path $env:APPDATA 'ATAS\Strategies'))
$ErrorActionPreference = 'Stop'
$dll = Join-Path $StrategiesDir 'FobBr0DemoStrategy.dll'
$lib = Join-Path $StrategiesDir 'FOB-Demo-lib'
if (-not (Test-Path $dll) -and -not (Test-Path $lib)) { Write-Host "Nicht installiert in $StrategiesDir."; return }
foreach ($t in @($dll) + (Get-ChildItem $lib -Filter *.dll -ErrorAction SilentlyContinue).FullName) {
    if ($t -and (Test-Path $t)) {
        try { $fs = [IO.File]::Open($t, 'Open', 'ReadWrite', 'None'); $fs.Close() }
        catch { throw "Gesperrt: $t – ATAS schließen, wenn keine Aufnahme läuft. Nichts wurde entfernt." }
    }
}
if (Test-Path $dll) { Remove-Item $dll -Force }
if (Test-Path $lib) { Remove-Item $lib -Recurse -Force }
Write-Host "Entfernt. Journal bleibt: $(Join-Path $env:APPDATA 'FOB\atas-demo') (bei Bedarf selbst löschen)."
Write-Host "In ATAS: offene Charts mit der Strategie vorher entfernen; gespeicherte Vorlagen zeigen sie sonst als fehlend."
